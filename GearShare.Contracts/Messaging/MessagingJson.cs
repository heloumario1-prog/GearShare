using System.Text.Json;
using System.Text.Json.Serialization;

namespace GearShare.Contracts;

public static class MessagingJson
{
    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            // Wire properties remain camelCase and are matched case-sensitively.
            PropertyNameCaseInsensitive = false,

            // Web defaults accept quoted numbers; event contracts must not.
            NumberHandling = JsonNumberHandling.Strict,

            // Required constructor arguments must actually appear in JSON.
            RespectRequiredConstructorParameters = true,

            // Reject explicit null for non-nullable parameters and properties.
            RespectNullableAnnotations = true
        };

        // Enum values are PascalCase strings (e.g. "AwaitingPayment");
        // numeric enum values are not accepted on the wire.
        options.Converters.Add(new JsonStringEnumConverter(
            namingPolicy: null,
            allowIntegerValues: false));

        return options;
    }
}
