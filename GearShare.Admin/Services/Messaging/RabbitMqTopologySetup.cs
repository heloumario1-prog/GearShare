using GearShare.Contracts;
using RabbitMQ.Client;

namespace GearShare.Admin.Services.Messaging;

public static class RabbitMqTopologySetup
{
    public static async Task DeclareAsync(
        IChannel channel,
        CancellationToken cancellationToken)
    {
        // Main topic exchange for GearShare events.
        await channel.ExchangeDeclareAsync(
            exchange: RabbitMqTopology.EventsExchange,
            type: RabbitMqTopology.EventsExchangeType,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        // Dead-letter exchange for rejected messages.
        await channel.ExchangeDeclareAsync(
            exchange: RabbitMqTopology.DeadLetterExchange,
            type: RabbitMqTopology.DeadLetterExchangeType,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        // Admin dead-letter queue.
        await channel.QueueDeclareAsync(
            queue: RabbitMqTopology.AdminDeadLetterQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);

        // Client dead-letter queue.
        await channel.QueueDeclareAsync(
            queue: RabbitMqTopology.ClientDeadLetterQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            queue: RabbitMqTopology.AdminDeadLetterQueue,
            exchange: RabbitMqTopology.DeadLetterExchange,
            routingKey: RabbitMqTopology.AdminDeadLetterRoutingKey,
            cancellationToken: cancellationToken);

        await channel.QueueBindAsync(
            queue: RabbitMqTopology.ClientDeadLetterQueue,
            exchange: RabbitMqTopology.DeadLetterExchange,
            routingKey: RabbitMqTopology.ClientDeadLetterRoutingKey,
            cancellationToken: cancellationToken);

        // Durable Admin inbox.
        await channel.QueueDeclareAsync(
            queue: RabbitMqTopology.AdminInboxQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] =
                    RabbitMqTopology.DeadLetterExchange,

                ["x-dead-letter-routing-key"] =
                    RabbitMqTopology.AdminDeadLetterRoutingKey
            },
            cancellationToken: cancellationToken);

        // Durable Client inbox.
        await channel.QueueDeclareAsync(
            queue: RabbitMqTopology.ClientInboxQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] =
                    RabbitMqTopology.DeadLetterExchange,

                ["x-dead-letter-routing-key"] =
                    RabbitMqTopology.ClientDeadLetterRoutingKey
            },
            cancellationToken: cancellationToken);

        // Client messages go to Admin.
        await channel.QueueBindAsync(
            queue: RabbitMqTopology.AdminInboxQueue,
            exchange: RabbitMqTopology.EventsExchange,
            routingKey: RabbitMqTopology.AdminBindingPattern,
            cancellationToken: cancellationToken);

        // Admin messages go to Client.
        await channel.QueueBindAsync(
            queue: RabbitMqTopology.ClientInboxQueue,
            exchange: RabbitMqTopology.EventsExchange,
            routingKey: RabbitMqTopology.ClientBindingPattern,
            cancellationToken: cancellationToken);
    }
}