using System.Text.Json;
using System.Text.Json.Nodes;
using Scalar.AspNetCore;

internal static class StoreReference
{
    private static readonly Lazy<byte[]> Document = new(() =>
    {
        using var stream = typeof(StoreReference).Assembly.GetManifestResourceStream("Store.OpenApi.json")
            ?? throw new InvalidOperationException("Missing embedded Store OpenAPI document.");
        var document = JsonNode.Parse(stream)!.AsObject();
        // The export uses a fixed localhost URL. Send requests to the current Kestrel origin.
        document["servers"] = new JsonArray(new JsonObject { ["url"] = "/" });

        // Keep authored tags and replace empty framework groups with sample areas.
        var tags = document["tags"]!.AsArray();
        for (var i = tags.Count - 1; i >= 0; i--)
        {
            var name = tags[i]!["name"]!.GetValue<string>();
            if (name.EndsWith("Endpoint", StringComparison.Ordinal) || name == "Store.Api") tags.RemoveAt(i);
        }
        foreach (var path in document["paths"]!.AsObject())
        {
            var parts = path.Key.Split('/');
            var area = parts[3] switch
            {
                "access" => "Authorization",
                "wire" => "Parameter styles",
                _ => parts[2] switch { "exchange" => "Exchange", "warehouse" => "Warehouse", "catalog" => "Catalog", _ => "Store" }
            };
            foreach (var entry in path.Value!.AsObject())
            {
                if (entry.Key == "additionalOperations")
                {
                    foreach (var custom in entry.Value!.AsObject()) custom.Value!["tags"] ??= new JsonArray(area);
                }
                else if (entry.Value is JsonObject operation && operation.ContainsKey("responses"))
                    operation["tags"] ??= new JsonArray(area);
            }
        }
        using var bytes = new MemoryStream();
        using (var writer = new Utf8JsonWriter(bytes)) document.WriteTo(writer);
        return bytes.ToArray();
    });

    internal static void MapStoreReference(this WebApplication app)
    {
        app.MapGet("/openapi/v1.json", () => Results.Bytes(Document.Value, "application/json"))
            .ExcludeFromDescription();
        app.MapScalarApiReference(options => options
            .WithTitle("Store API Reference")
            .DisableAgent()
            .AddDocument("v1", "Store API", "/openapi/v1.json"))
            .ExcludeFromDescription();
    }
}
