using System.Text.Json.Nodes;
using Microsoft.OpenApi.Reader;
using Microsoft.OpenApi.YamlReader;
using SharpYaml.Serialization;

namespace AutoStack.OpenAPIMediator.Core;

// Microsoft.OpenApi 3.10.0 can dereference a null schema while registering boolean property schemas.
// Retry only a failed 3.1 or 3.2 read. The two object forms are equivalent in JSON Schema 2020-12.
internal static class BooleanSchemaReader
{
    internal static ReadResult? Retry(string input, string format, OpenApiReaderSettings settings, CancellationToken ct)
    {
        JsonNode? root;
        if (format == "yaml")
        {
            var yaml = new YamlStream();
            using var reader = new StringReader(input);
            yaml.Load(reader);
            if (yaml.Documents.Count != 1) return null;
            root = YamlConverter.ToJsonNode(yaml.Documents[0]);
        }
        else root = JsonNode.Parse(input);
        if (root is not JsonObject document || document["openapi"]?.ToString() is not { } version ||
            !(version.StartsWith("3.1.", StringComparison.Ordinal) || version.StartsWith("3.2.", StringComparison.Ordinal)))
            return null;
        var changed = false;

        void Schema(JsonNode? value)
        {
            ct.ThrowIfCancellationRequested();
            if (value is not JsonObject schema) return;
            foreach (var map in new[] { "properties", "patternProperties", "$defs", "dependentSchemas" })
                if (schema[map] is JsonObject nested) ConvertMap(nested);
            foreach (var keyword in new[] { "items", "if", "then", "else", "not", "propertyNames", "contains", "additionalProperties" })
                Schema(schema[keyword]);
            foreach (var keyword in new[] { "oneOf", "anyOf", "allOf", "prefixItems" })
                if (schema[keyword] is JsonArray alternatives)
                    foreach (var item in alternatives) Schema(item);
        }

        void ConvertMap(JsonObject map)
        {
            foreach (var entry in map.ToArray())
            {
                if (entry.Value is JsonValue literal && literal.TryGetValue<bool>(out var allowed))
                {
                    map[entry.Key] = allowed ? new JsonObject() : new JsonObject { ["not"] = new JsonObject() };
                    changed = true;
                }
                else Schema(entry.Value);
            }
        }

        void Visit(JsonNode? node)
        {
            ct.ThrowIfCancellationRequested();
            if (node is JsonArray array)
                foreach (var item in array) Visit(item);
            if (node is not JsonObject obj) return;
            foreach (var entry in obj)
            {
                if (entry.Key == "schema") Schema(entry.Value);
                else if (entry.Key is not ("examples" or "example" or "value" or "schemas") &&
                    !entry.Key.StartsWith("x-", StringComparison.OrdinalIgnoreCase))
                    Visit(entry.Value);
            }
        }

        if (document["components"]?["schemas"] is JsonObject components) ConvertMap(components);
        Visit(document);
        if (!changed) return null;
        return OpenApiYamlReader.Read(document, new Uri("https://openapi.invalid/"), settings);
    }
}
