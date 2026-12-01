using System.Text;
using System.Text.Json;
using GearShare.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace GearShare.Admin.Services.Messaging;

public sealed class AdminInboxConsumer(
    RabbitMqConnectionManager connectionManager,
    IServiceScopeFactory scopeFactory,
    ILogger<AdminInboxConsumer> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "GearShare Admin Inbox service started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var connection =
                    connectionManager.CurrentConnection;

                if (connection is not null)
                {
                    await ConsumeInboxAsync(
                        connection,
                        stoppingToken);
                }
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
                    "Admin Inbox service failed; reconnecting.");
            }

            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(5),
                    stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task ConsumeInboxAsync(
        IConnection connection,
        CancellationToken stoppingToken)
    {
        await using var channel =
            await connection.CreateChannelAsync(
                cancellationToken: stoppingToken);

        await RabbitMqTopologySetup.DeclareAsync(
            channel,
            stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                var payloadJson = Encoding.UTF8.GetString(
                    delivery.Body.Span);

                using var document = JsonDocument.Parse(
                    payloadJson);

                if (!document.RootElement.TryGetProperty(
                        "messageType",
                        out var messageTypeProperty))
                {
                    throw new JsonException(
                        "Message type is missing.");
                }

                var messageType =
                    messageTypeProperty.GetString();

                if (string.IsNullOrWhiteSpace(messageType))
                {
                    throw new JsonException(
                        "Message type is invalid.");
                }

                var expectedRoutingKey = messageType switch
                {
                    MessageTypes.CatalogSyncRequested =>
                        RoutingKeys.CatalogSyncRequested,

                    MessageTypes.RentalInquiryRequested =>
                        RoutingKeys.RentalInquiryRequested,

                    MessageTypes.RentalOfferAccepted =>
                        RoutingKeys.RentalOfferAccepted,

                    MessageTypes.PaymentResultRecorded =>
                        RoutingKeys.PaymentResultRecorded,

                    MessageTypes.RentalCancellationRequested =>
                        RoutingKeys.RentalCancellationRequested,

                    MessageTypes.RentalReservationWithdrawalRequested =>
                        RoutingKeys.RentalReservationWithdrawalRequested,

                    _ => throw new NotSupportedException(
                        $"Unsupported incoming message: {messageType}")
                };

                if (delivery.RoutingKey != expectedRoutingKey)
                {
                    throw new ArgumentException(
                        $"Invalid routing key for message type {messageType}.");
                }

                using var scope = scopeFactory.CreateScope();

                var processor = scope.ServiceProvider
                    .GetRequiredService<AdminInboxProcessor>();

                await processor.ProcessAsync(
                    messageType,
                    payloadJson,
                    stoppingToken);

                await channel.BasicAckAsync(
                    deliveryTag: delivery.DeliveryTag,
                    multiple: false,
                    cancellationToken: stoppingToken);
                // Push only after durable processing and ACK; never retry a broker
                // delivery because a browser notification failed.
                try
                {
                    await scope.ServiceProvider.GetRequiredService<StaffNotificationService>()
                        .NotifyAsync(document.RootElement.GetProperty("messageId").GetGuid(), stoppingToken);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Staff notification push failed; feed reconciliation will recover.");
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                // The unacknowledged message can be redelivered
                // when the channel closes.
            }
            catch (Exception ex)
            {
                if (InboxFailurePolicy.ShouldDeadLetter(ex))
                {
                    logger.LogWarning(ex, "Persistent or invalid Inbox message. Dead-lettering.");
                    await channel.BasicNackAsync(delivery.DeliveryTag, false, false, stoppingToken);
                    return;
                }

                logger.LogError(ex, "Transient Inbox processing failure. Requeueing.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                await channel.BasicNackAsync(
                    deliveryTag: delivery.DeliveryTag,
                    multiple: false,
                    requeue: true,
                    cancellationToken: stoppingToken);
            }
        };

        await channel.BasicConsumeAsync(
            queue: RabbitMqTopology.AdminInboxQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation(
            "Admin Inbox is consuming messages from {Queue}.",
            RabbitMqTopology.AdminInboxQueue);

        while (!stoppingToken.IsCancellationRequested &&
               channel.IsOpen &&
               ReferenceEquals(
                   connectionManager.CurrentConnection,
                   connection))
        {
            await Task.Delay(
                TimeSpan.FromSeconds(1),
                stoppingToken);
        }
    }
}
