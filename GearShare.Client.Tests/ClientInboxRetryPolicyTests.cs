using System.Text;
using System.Text.Json;
using GearShare.Client.Services.Messaging;
using Microsoft.EntityFrameworkCore;

namespace GearShare.Client.Tests;

public sealed class ClientInboxRetryPolicyTests
{
    [Fact]
    public void Persistent_failure_is_dead_lettered_after_the_attempt_limit()
    {
        var policy = new ClientInboxRetryPolicy();
        var failure = new InvalidOperationException("Category is unavailable.");

        for (int attempt = 1; attempt < ClientInboxRetryPolicy.MaxProcessingAttempts; attempt++)
        {
            Assert.Equal(InboxFailureAction.Requeue, policy.RecordFailure("message-1", failure));
            Assert.Equal(attempt, policy.AttemptsFor("message-1"));
        }

        Assert.Equal(InboxFailureAction.DeadLetter, policy.RecordFailure("message-1", failure));
        Assert.Equal(0, policy.AttemptsFor("message-1"));
    }

    [Fact]
    public void Attempts_are_counted_per_message()
    {
        var policy = new ClientInboxRetryPolicy();
        var failure = new InvalidOperationException("boom");

        policy.RecordFailure("a", failure);
        policy.RecordFailure("a", failure);
        policy.RecordFailure("b", failure);

        Assert.Equal(2, policy.AttemptsFor("a"));
        Assert.Equal(1, policy.AttemptsFor("b"));
    }

    [Fact]
    public void Successful_processing_resets_the_counter()
    {
        var policy = new ClientInboxRetryPolicy();
        policy.RecordFailure("a", new InvalidOperationException("boom"));

        policy.Forget("a");

        Assert.Equal(0, policy.AttemptsFor("a"));
    }

    [Theory]
    [InlineData(typeof(TimeoutException))]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(DbUpdateConcurrencyException))]
    public void Infrastructure_failures_are_retried_without_limit(Type exceptionType)
    {
        var policy = new ClientInboxRetryPolicy();
        var failure = (Exception)Activator.CreateInstance(exceptionType, "outage")!;

        for (int i = 0; i < ClientInboxRetryPolicy.MaxProcessingAttempts * 3; i++)
        {
            Assert.Equal(InboxFailureAction.Requeue, policy.RecordFailure("m", failure));
        }

        Assert.Equal(0, policy.AttemptsFor("m"));
    }

    [Fact]
    public void Wrapped_infrastructure_failure_is_transient()
    {
        var wrapped = new InvalidOperationException("strategy", new TimeoutException("db"));
        Assert.True(ClientInboxRetryPolicy.IsTransient(wrapped));
    }

    [Fact]
    public void Invalid_payloads_are_dead_lettered_immediately()
    {
        var policy = new ClientInboxRetryPolicy();
        Assert.Equal(InboxFailureAction.DeadLetter, policy.RecordFailure("x", new JsonException("bad")));
        Assert.Equal(InboxFailureAction.DeadLetter, policy.RecordFailure("y", new NotSupportedException("bad")));
    }

    [Fact]
    public void Message_key_uses_envelope_message_id()
    {
        var id = Guid.NewGuid().ToString();
        var body = JsonSerializer.SerializeToUtf8Bytes(new { messageId = id, payload = new { } });

        Assert.Equal(id, ClientInboxRetryPolicy.MessageKey(body));
    }

    [Fact]
    public void Message_key_falls_back_to_a_stable_content_hash()
    {
        var body = Encoding.UTF8.GetBytes("not json");

        string first = ClientInboxRetryPolicy.MessageKey(body);

        Assert.StartsWith("sha256:", first);
        Assert.Equal(first, ClientInboxRetryPolicy.MessageKey(body));
    }
}
