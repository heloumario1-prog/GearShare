
using System.Text;
using GearShare.Client.Data;
using GearShare.Client.Models.Messaging;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;

namespace GearShare.Client.Services.Messaging;

public sealed class OutboxPublisher(
    IServiceScopeFactory scopeFactory,
    RabbitMqConnectionManager connectionManager,
    ILogger<OutboxPublisher> logger
) : BackgroundService
{
    private static readonly TimeSpan PollInterval =
        TimeSpan.FromSeconds(3);

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "GearShare Outbox publisher started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex, "Outbox publishing cycle failed.");
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task PublishPendingAsync(
        CancellationToken cancellationToken)
    {
        var connection = connectionManager.CurrentConnection;

        if (connection == null)
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        DateTime now = DateTime.UtcNow;

        var pendingMessages = await context.OutboxMessages
            .Where(m =>
                m.PublishedAtUtc == null &&
                (m.NextAttemptAtUtc == null ||
                 m.NextAttemptAtUtc <= now))
            .OrderBy(m => m.CreatedAtUtc)
            .Take(20)
            .ToListAsync(cancellationToken);

        if (pendingMessages.Count == 0)
        {
            return;
        }

        var channelOptions = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);

        await using var channel =
            await connection.CreateChannelAsync(
                channelOptions, cancellationToken);

        await RabbitMqTopologySetup.DeclareAsync(
            channel,
            cancellationToken);


        foreach (OutboxMessage message in pendingMessages)
        {
            try
            {
                var properties = new BasicProperties
                {
                    Persistent = true,
                    ContentType = "application/json",
                    MessageId = message.MessageId.ToString(),
                    CorrelationId = message.CorrelationId.ToString()
                };

                byte[] body =
                    Encoding.UTF8.GetBytes(message.PayloadJson);

                using var timeout =
                    CancellationTokenSource.CreateLinkedTokenSource(
                        cancellationToken);

                timeout.CancelAfter(TimeSpan.FromSeconds(15));

                await channel.BasicPublishAsync(
                    exchange: message.Exchange,
                    routingKey: message.RoutingKey,
                    mandatory: true,
                    basicProperties: properties,
                    body: body,
                    cancellationToken: timeout.Token);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                message.AttemptCount++;

                int delaySeconds = Math.Min(
                    300,
                    5 * (int)Math.Pow(
                        2, Math.Min(message.AttemptCount - 1, 6)));

                message.NextAttemptAtUtc =
                    DateTime.UtcNow.AddSeconds(delaySeconds);

                message.LastError = ex.Message.Length > 2000
                    ? ex.Message[..2000]
                    : ex.Message;

                await context.SaveChangesAsync(
                    cancellationToken);

                logger.LogWarning(
                    ex,
                    "Failed to publish message {MessageId}. " +
                    "Attempt {AttemptCount}. Retry in {Delay}s.",
                    message.MessageId,
                    message.AttemptCount,
                    delaySeconds);

                // Recreate the channel on the next cycle.
                return;
            }

            message.AttemptCount++;
            message.PublishedAtUtc = DateTime.UtcNow;
            message.NextAttemptAtUtc = null;
            message.LastError = null;

            await context.SaveChangesAsync(cancellationToken);

            logger.LogInformation(
                "Outbox message {MessageId} confirmed by RabbitMQ.",
                message.MessageId);
        }
    }
}
