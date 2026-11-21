using System.Text.Json;
using System.Text.Json.Serialization;

namespace GearShare.Contracts;

public static class MessagingJson
{
    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = false
        };

        // Enum strings are PascalCase (e.g. "AwaitingPayment");
        // JSON property names are camelCase (e.g. "messageId").
        options.Converters.Add(new JsonStringEnumConverter(
            namingPolicy: null,
            allowIntegerValues: false));

        return options;
    }
}
