using System.IO;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Admin.Services.Messaging;

public static class InboxFailurePolicy
{
    private static readonly HashSet<int> TransientSqlErrorNumbers =
    [
        -2, 20, 64, 233, 258, 1205, 1222, 10053, 10054, 10060,
        40197, 40501, 40613, 10928, 10929
    ];

    public static bool ShouldDeadLetter(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var sqlException = FindInner<SqlException>(exception);
        if (sqlException is not null)
        {
            return sqlException.Errors.Cast<SqlError>()
                .Any(error => !TransientSqlErrorNumbers.Contains(error.Number));
        }

        // A racing Admin approval or withdrawal can cause an optimistic
        // concurrency exception; RabbitMQ must retry, not dead-letter it.
        if (exception is DbUpdateConcurrencyException)
            return false;

        if (exception is JsonException or ArgumentException or
            NotSupportedException or InvalidOperationException)
        {
            return true;
        }

        if (exception is DbUpdateException)
        {
            return true;
        }

        if (exception is IOException or SocketException or TimeoutException ||
            exception.GetType().Namespace?.StartsWith("RabbitMQ.Client.Exceptions", StringComparison.Ordinal) == true)
        {
            return false;
        }

        // Unknown processor exceptions are treated as persistent poison-message
        // failures. Known infrastructure failures above remain retryable.
        return true;
    }

    private static TException? FindInner<TException>(Exception exception)
        where TException : Exception
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is TException match)
            {
                return match;
            }
        }

        return null;
    }
}
