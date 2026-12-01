
using System.Text.Json;
using GearShare.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace GearShare.Client.Services.Messaging;

public sealed class CatalogInboxConsumer(
    IServiceScopeFactory scopeFactory,
    RabbitMqConnectionManager connectionManager,
    ClientInboxRetryPolicy retryPolicy,
    ILogger<CatalogInboxConsumer> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "GearShare Client catalogue Inbox consumer started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var connection =
                    connectionManager.CurrentConnection;

                if (connection is not null)
                {
                    await ConsumeOnConnectionAsync(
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
                    "Catalogue consumer failed; reconnecting.");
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

    private async Task ConsumeOnConnectionAsync(
        IConnection connection,
        CancellationToken stoppingToken)
    {
        await using var channel =
            await connection.CreateChannelAsync(
                cancellationToken: stoppingToken);

        // Uses the topology helper created in Phase 5 Step 1.
        await RabbitMqTopologySetup.DeclareAsync(
            channel,
            stoppingToken);

        // Process one delivery at a time.
        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);

        var consumer =
            new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                using var scope =
                    scopeFactory.CreateScope();



                if (delivery.RoutingKey ==
                    RoutingKeys.RentalReservationWithdrawalResolved)
                {
                    var processor = scope.ServiceProvider
                        .GetRequiredService<RentalReservationWithdrawalInboxProcessor>();
                    await processor.ProcessAsync(
                        delivery.RoutingKey, delivery.Body, stoppingToken);
                }
                else if (delivery.RoutingKey ==
                    RoutingKeys.RentalCancellationRejected)
                {
                    var processor = scope.ServiceProvider
                        .GetRequiredService<RentalCancellationInboxProcessor>();

                    await processor.ProcessAsync(
                        delivery.RoutingKey,
                        delivery.Body,
                        stoppingToken);
                }
                else if (delivery.RoutingKey ==
                         RoutingKeys.BookingStatusChanged)
                {
                    var processor = scope.ServiceProvider
                        .GetRequiredService<BookingStatusInboxProcessor>();

                    await processor.ProcessAsync(
                        delivery.RoutingKey,
                        delivery.Body,
                        stoppingToken);
                }
                else if (
                    delivery.RoutingKey == RoutingKeys.RentalBookingConfirmed ||
                    delivery.RoutingKey == RoutingKeys.RentalBookingRejected)
                {
                    var processor = scope.ServiceProvider
                        .GetRequiredService<RentalBookingInboxProcessor>();

                    await processor.ProcessAsync(
                        delivery.RoutingKey,
                        delivery.Body,
                        stoppingToken);
                }
                else if (
                    delivery.RoutingKey == RoutingKeys.RentalOfferPrepared ||
                    delivery.RoutingKey == RoutingKeys.RentalInquiryRejected)
                {
                    var processor = scope.ServiceProvider
                        .GetRequiredService<RentalOfferInboxProcessor>();

                    await processor.ProcessAsync(
                        delivery.RoutingKey,
                        delivery.Body,
                        stoppingToken);
                }

                else if (delivery.RoutingKey ==
                         RoutingKeys.RentalStatusChanged)
                {
                    var processor = scope.ServiceProvider
                        .GetRequiredService<RentalStatusInboxProcessor>();

                    await processor.ProcessAsync(
                        delivery.RoutingKey,
                        delivery.Body,
                        stoppingToken);
                }

                else
                {
                    var processor = scope.ServiceProvider
                        .GetRequiredService<CatalogInboxProcessor>();

                    await processor.ProcessAsync(
                        delivery.RoutingKey,
                        delivery.Body,
                        stoppingToken);
                }


                // Persist the notification before ACK. A retry reuses MessageId.
                var notifications = scope.ServiceProvider.GetRequiredService<GearShare.Client.Services.RentalNotificationService>();
                var notificationOwner = await notifications.PersistAsync(delivery.RoutingKey, delivery.Body, stoppingToken);

                retryPolicy.Forget(
                    ClientInboxRetryPolicy.MessageKey(delivery.Body));

                // ACK only after SQL transaction commits.
                await channel.BasicAckAsync(
                    delivery.DeliveryTag,
                    multiple: false,
                    cancellationToken: stoppingToken);

                // Best-effort UI notification must never affect broker acknowledgement.
                try
                {
                    if (notificationOwner != null)
                        await notifications.NotifyAsync(notificationOwner, stoppingToken);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Rental UI notification failed; status polling will recover.");
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                // Unacknowledged messages can be redelivered.
            }
            catch (Exception ex)
                when (ex is JsonException or NotSupportedException)
            {
                logger.LogError(
                    ex,
                    "Invalid or unsupported Client event: {RoutingKey}",
                    delivery.RoutingKey);

                // Send rejected messages to the configured DLQ.
                await channel.BasicNackAsync(
                    delivery.DeliveryTag,
                    multiple: false,
                    requeue: false,
                    cancellationToken: stoppingToken);
            }
            catch (Exception ex)
            {
                string messageKey = ClientInboxRetryPolicy.MessageKey(delivery.Body);

                if (retryPolicy.RecordFailure(messageKey, ex) ==
                    InboxFailureAction.DeadLetter)
                {
                    logger.LogError(
                        ex,
                        "Client event {RoutingKey} ({MessageKey}) failed " +
                        "{MaxAttempts} times; dead-lettering.",
                        delivery.RoutingKey,
                        messageKey,
                        ClientInboxRetryPolicy.MaxProcessingAttempts);

                    await channel.BasicNackAsync(
                        delivery.DeliveryTag,
                        multiple: false,
                        requeue: false,
                        cancellationToken: stoppingToken);
                    return;
                }

                logger.LogError(
                    ex,
                    "Failed to process {RoutingKey} (attempt {Attempt}); retrying.",
                    delivery.RoutingKey,
                    retryPolicy.AttemptsFor(messageKey));

                try
                {
                    // Avoid an immediate retry loop.
                    await Task.Delay(
                        TimeSpan.FromSeconds(5),
                        stoppingToken);

                    await channel.BasicNackAsync(
                        delivery.DeliveryTag,
                        multiple: false,
                        requeue: true,
                        cancellationToken: stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    // RabbitMQ will handle redelivery after closure.
                }
            }
        };

        await channel.BasicConsumeAsync(
            queue: RabbitMqTopology.ClientInboxQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        logger.LogInformation(
            "Consuming from {Queue} with manual acknowledgements.",
            RabbitMqTopology.ClientInboxQueue);

        // Keep the channel alive while the connection is healthy.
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