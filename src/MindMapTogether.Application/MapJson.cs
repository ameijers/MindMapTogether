using System.Text.Json;
using System.Text.Json.Serialization;

namespace MindMapTogether.Application;

/// <summary>The one JSON format for maps, used by the API, the SignalR hub and the database.</summary>
public static class MapJson
{
    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Configure(options);
        return options;
    }

    public static void Configure(JsonSerializerOptions options)
    {
        options.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
        options.RespectNullableAnnotations = true;
        options.RespectRequiredConstructorParameters = true;

        // The "kind" of an operation payload may come after its other properties: neither browsers
        // nor Cosmos DB promise an order.
        options.AllowOutOfOrderMetadataProperties = true;
    }
}
