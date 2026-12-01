using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Services.Messaging;

public enum InboxFailureAction
{
    Requeue,
    DeadLetter
}

/// <summary>
/// Decides what the Client Inbox consumer does with a failed delivery.
/// Infrastructure outages (SQL Server, network, RabbitMQ) are retried
/// without limit so no message is dead-lettered just because a dependency
/// was briefly down. Any other processing failure is retried a bounded
/// number of times (this also covers short ordering races) and then routed
/// to the Client dead-letter queue, so one poison message cannot block the
/// single-prefetch queue forever.
/// </summary>
public sealed class ClientInboxRetryPolicy
{
    public const int MaxProcessingAttempts = 10;

    private static readonly HashSet<int> TransientSqlErrorNumbers =
    [
        -2, 20, 64, 233, 258, 1205, 1222, 4060, 10053, 10054, 10060,
        40197, 40501, 40613, 10928, 10929
    ];

    private readonly ConcurrentDictionary<string, int> attempts = new();

    public static bool IsTransient(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException sql)
            {
                return sql.Errors.Cast<SqlError>()
                    .All(error => TransientSqlErrorNumbers.Contains(error.Number));
            }

            if (current is DbUpdateConcurrencyException or IOException or
                SocketException or TimeoutException)
            {
                return true;
            }

            if (current.GetType().Namespace?.StartsWith(
                    "RabbitMQ.Client.Exceptions", StringComparison.Ordinal) == true)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Records one failed attempt for <paramref name="messageKey"/> and
    /// returns the action to take.
    /// </summary>
    public InboxFailureAction RecordFailure(string messageKey, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(messageKey);

        if (exception is JsonException or NotSupportedException)
        {
            attempts.TryRemove(messageKey, out _);
            return InboxFailureAction.DeadLetter;
        }

        if (IsTransient(exception))
        {
            return InboxFailureAction.Requeue;
        }

        int count = attempts.AddOrUpdate(messageKey, 1, (_, previous) => previous + 1);
        if (count >= MaxProcessingAttempts)
        {
            attempts.TryRemove(messageKey, out _);
            return InboxFailureAction.DeadLetter;
        }

        return InboxFailureAction.Requeue;
    }

    public int AttemptsFor(string messageKey) =>
        attempts.TryGetValue(messageKey, out int count) ? count : 0;

    public void Forget(string messageKey) => attempts.TryRemove(messageKey, out _);

    /// <summary>
    /// Uses the envelope's messageId when present; otherwise a content hash,
    /// so repeated deliveries of the same malformed body share a counter.
    /// </summary>
    public static string MessageKey(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("messageId", out var id) &&
                id.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(id.GetString()))
            {
                return id.GetString()!;
            }
        }
        catch (JsonException)
        {
            // Fall through to the content hash.
        }

        return "sha256:" + Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(body.Span));
    }
}
