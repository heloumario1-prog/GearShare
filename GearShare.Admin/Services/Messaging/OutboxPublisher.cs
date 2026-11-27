using System.Text;
using GearShare.Admin.Data;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;

namespace GearShare.Admin.Services.Messaging;

public sealed class OutboxPublisher(
    IServiceScopeFactory scopeFactory,
    RabbitMqConnectionManager connectionManager,
    ILogger<OutboxPublisher> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "GearShare Admin Outbox Publisher started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var connection =
                    connectionManager.CurrentConnection;

                if (connection is not null)
                {
                    await PublishPendingMessagesAsync(
                        connection,
                        stoppingToken);
                }

                await Task.Delay(
                    TimeSpan.FromSeconds(3),
                    stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Outbox Publisher failed. Retrying.");

                await Task.Delay(
                    TimeSpan.FromSeconds(5),
                    stoppingToken);
            }
        }
    }

    private async Task PublishPendingMessagesAsync(
        IConnection connection,
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        var now = DateTime.UtcNow;

        var messages = await context.OutboxMessages
            .Where(m =>
                m.PublishedAtUtc == null &&
                (m.NextAttemptAtUtc == null ||
                 m.NextAttemptAtUtc <= now))
            .OrderBy(m => m.CreatedAtUtc)
            .ThenBy(m => m.MessageId)
            .Take(20)
            .ToListAsync(cancellationToken);

        if (messages.Count == 0)
        {
            return;
        }

        var channelOptions = new CreateChannelOptions(
            publisherConfirmationsEnabled: true,
            publisherConfirmationTrackingEnabled: true);

        await using var channel =
            await connection.CreateChannelAsync(
                channelOptions,
                cancellationToken);

        await RabbitMqTopologySetup.DeclareAsync(
            channel,
            cancellationToken);

        foreach (var message in messages)
        {
            var properties = new BasicProperties
            {
                ContentType = "application/json",
                Persistent = true,
                MessageId = message.MessageId.ToString(),
                CorrelationId = message.CorrelationId.ToString(),
                Type = message.MessageType
            };

            var body = Encoding.UTF8.GetBytes(
                message.PayloadJson);

            try
            {
                using var publishTimeout =
                    CancellationTokenSource
                        .CreateLinkedTokenSource(
                            cancellationToken);

                publishTimeout.CancelAfter(
                    TimeSpan.FromSeconds(15));

                await channel.BasicPublishAsync(
                    exchange: message.Exchange,
                    routingKey: message.RoutingKey,
                    mandatory: true,
                    basicProperties: properties,
                    body: body,
                    cancellationToken: publishTimeout.Token);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                message.AttemptCount++;

                var retrySeconds = Math.Min(
                    300,
                    5 * Math.Pow(
                        2,
                        Math.Min(message.AttemptCount - 1, 6)));

                message.NextAttemptAtUtc =
                    DateTime.UtcNow.AddSeconds(retrySeconds);

                message.LastError = ex.Message.Length > 2000
                    ? ex.Message[..2000]
                    : ex.Message;

                await context.SaveChangesAsync(
                    cancellationToken);

                logger.LogWarning(
                    ex,
                    "Failed to publish Outbox message {MessageId}.",
                    message.MessageId);

                return;
            }

            message.PublishedAtUtc = DateTime.UtcNow;
            message.NextAttemptAtUtc = null;
            message.LastError = null;

            await context.SaveChangesAsync(
                cancellationToken);

            logger.LogInformation(
                "Published Outbox message {MessageId} of type {MessageType}.",
                message.MessageId,
                message.MessageType);
        }
    }
}