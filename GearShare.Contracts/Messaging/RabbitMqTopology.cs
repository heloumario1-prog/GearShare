namespace GearShare.Contracts;

public static class RabbitMqTopology
{
    public const string EventsExchange = "gearshare.events";
    public const string EventsExchangeType = "topic";

    public const string AdminInboxQueue = "gearshare.admin.inbox";
    public const string ClientInboxQueue = "gearshare.client.inbox";

    public const string AdminBindingPattern = "client.#";
    public const string ClientBindingPattern = "admin.#";

    public const string DeadLetterExchange = "gearshare.dead-letter";
    public const string DeadLetterExchangeType = "direct";
    public const string AdminDeadLetterQueue = "gearshare.admin.dead-letter";
    public const string ClientDeadLetterQueue = "gearshare.client.dead-letter";
    public const string AdminDeadLetterRoutingKey = "admin";
    public const string ClientDeadLetterRoutingKey = "client";
}
