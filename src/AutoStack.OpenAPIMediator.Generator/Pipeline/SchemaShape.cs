using System.Text.Json.Nodes;

namespace AutoStack.OpenAPIMediator.Generator.Pipeline;

// Compare reachable validation and serialization constraints as well as the
// generated declaration. A shared reference may resolve differently in each file.
internal static class SchemaShape
{
    internal static string Of(JsonObject root, JsonObject document, CancellationToken ct)
    {
        var pending = new Queue<string>();
        var components = new SortedDictionary<string, string>(StringComparer.Ordinal);
        const string prefix = "#/components/schemas/";

        JsonNode? Visit(JsonNode? node, bool schema)
        {
            ct.ThrowIfCancellationRequested();
            if (node is JsonArray array)
                return new JsonArray(array.Select(n => Visit(n, schema)).ToArray());
            if (node is not JsonObject obj) return node?.DeepClone();
            var result = new JsonObject();
            foreach (var pair in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                var key = pair.Key;
                if (schema && key is "title" or "description" or "example" or "examples" or "externalDocs") continue;
                if (schema && key == "$ref" && pair.Value?.GetValue<string>() is { } pointer &&
                    pointer.StartsWith(prefix, StringComparison.Ordinal))
                    pending.Enqueue(pointer.Substring(prefix.Length).Replace("~1", "/").Replace("~0", "~"));
                if (schema && key is "default" or "const" or "enum" or "discriminator" or "xml")
                    result[key] = pair.Value?.DeepClone();
                else if (schema && key == "required" && pair.Value is JsonArray required)
                    result[key] = new JsonArray(required.OrderBy(n => n?.ToString(), StringComparer.Ordinal)
                        .Select(n => n?.DeepClone()).ToArray());
                else result[key] = Visit(pair.Value, !schema || key is not ("properties" or "patternProperties" or "$defs"));
            }
            return result;
        }

        var shape = Visit(root, true)!.ToJsonString();
        while (pending.Count > 0)
        {
            var id = pending.Dequeue();
            if (components.ContainsKey(id)) continue;
            var target = document["components"]?["schemas"]?[id] ??
                throw new ContractError(201, $"Missing referenced schema '{id}'.");
            components.Add(id, Visit(target, true)!.ToJsonString());
        }
        return shape + string.Concat(components.Select(p => Quote(p.Key) + p.Value));
    }
}
