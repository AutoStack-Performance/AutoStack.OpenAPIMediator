#if STORE_EXPORT
using Microsoft.OpenApi;
using System.Text.Json.Nodes;

internal static class StoreExport
{
    // Drop only schemas no longer reachable after replacing inferred DTOs.
    internal static void RemoveUnusedSchemas(OpenApiDocument document)
    {
        if (document.Components?.Schemas is not { } schemas) return;
        using var text = new StringWriter();
        document.SerializeAsV32(new OpenApiJsonWriter(text));
        var root = JsonNode.Parse(text.ToString())!.AsObject();
        var definitions = root["components"]?["schemas"]?.AsObject();
        if (definitions == null) return;
        root["components"]!.AsObject().Remove("schemas");
        var used = new HashSet<string>();
        var resources = definitions.Where(p => p.Value is JsonObject obj && obj["$id"] != null)
            .ToLookup(p => p.Value!["$id"]!.GetValue<string>(), StringComparer.Ordinal);
        void Visit(JsonNode? node)
        {
            if (node is JsonArray list) foreach (var item in list) Visit(item);
            if (node is JsonObject map)
            {
                foreach (var item in map)
                {
                    if (item.Key is "$dynamicRef" or "$schema" && item.Value is JsonValue uri)
                        foreach (var definition in resources[uri.GetValue<string>().Split('#')[0]])
                            if (used.Add(definition.Key)) Visit(definition.Value);
                    Visit(item.Value);
                }
            }
            const string prefix = "#/components/schemas/";
            if (node is JsonValue val && val.TryGetValue<string>(out var reference) &&
                reference.StartsWith(prefix, StringComparison.Ordinal))
            {
                var name = reference[prefix.Length..].Split('/')[0];
                if (used.Add(name)) Visit(definitions[name]);
            }
        }
        Visit(root);
        foreach (var key in schemas.Keys.Except(used).ToArray()) schemas.Remove(key);
    }
}
#endif
