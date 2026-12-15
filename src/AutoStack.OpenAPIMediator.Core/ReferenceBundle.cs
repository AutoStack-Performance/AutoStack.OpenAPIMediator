using System.Text.Json.Nodes;
using Microsoft.OpenApi.YamlReader;
using SharpYaml.Serialization;

namespace AutoStack.OpenAPIMediator.Core;

/// <summary>Imports only explicitly provided documents. No filesystem or URL access.</summary>
public sealed class ReferenceBundle
{
    private readonly Dictionary<string, string> sources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, JsonNode> parsed = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Path, string Pointer), string> imported = [];
    private readonly HashSet<(string, string)> expanding = [];
    private readonly CancellationToken cancellation;
    private readonly string entry;
    private readonly JsonObject document;
    private int remaining = 500_000;

    private ReferenceBundle(string path, string text, IEnumerable<KeyValuePair<string,string>> files, CancellationToken ct)
    {
        cancellation = ct;
        entry = Normalize(path);
        sources.Add(entry, text);
        foreach (var pair in files)
        {
            var name = Normalize(pair.Key);
            if (sources.ContainsKey(name)) throw new FormatException($"Duplicate reference input '{name}'.");
            sources.Add(name, pair.Value);
        }
        document = Read(entry).DeepClone().AsObject();
    }

    public static JsonObject Source(string path, string text, CancellationToken ct) =>
        new ReferenceBundle(path, text, [], ct).document;

    public static string Resolve(string path, string text, IEnumerable<KeyValuePair<string,string>> files, CancellationToken ct)
    {
        var bundle = new ReferenceBundle(path, text, files, ct);
        bundle.Walk(bundle.document, bundle.entry, "", 0);
        return bundle.document.ToJsonString();
    }

    private static string Normalize(string path)
    {
        var parts = new List<string>();
        foreach (var part in path.Replace('\\','/').Split('/'))
        {
            if (part is "" or ".") continue;
            if (part == ".." && parts.Count > 0 && parts[parts.Count - 1] != "..") parts.RemoveAt(parts.Count - 1);
            else parts.Add(part);
        }
        return (path.StartsWith("/", StringComparison.Ordinal) ? "/" : "") + string.Join("/", parts);
    }

    private JsonNode Read(string path)
    {
        if (parsed.TryGetValue(path, out var existing)) return existing;
        if (!sources.TryGetValue(path, out var value))
            throw new FormatException($"Declare '{path}' as OpenApiMediatorReference.");
        try
        {
            JsonNode? node;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".json": node = JsonNode.Parse(value); break;
                case ".yaml":
                case ".yml":
                    var yaml = new YamlStream();
                    using (var reader = new StringReader(value)) yaml.Load(reader);
                    node = YamlConverter.ToJsonNode(yaml.Documents.Single());
                    break;
                default: throw new FormatException("Expected YAML or JSON.");
            }
            return parsed[path] = node ?? throw new FormatException("Empty reference.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new FormatException($"Invalid reference input '{path}': {ex.Message}", ex);
        }
    }

    // Preserve resource boundaries so dynamic scope is resolved by the schema evaluator.
    // Only declared inputs may introduce a resource, never fetch the URI in its $id.
    private readonly Dictionary<string, string> resourceIds = new(StringComparer.Ordinal);

    private void ImportDynamic(JsonObject obj, string path, string raw, int depth)
    {
        var parts = raw.Split(['#'], 2);
        var relative = Uri.UnescapeDataString(parts[0]);
        if (relative.StartsWith("/", StringComparison.Ordinal) || relative.IndexOfAny([':', '\\', '?', '\0']) >= 0)
            throw new FormatException($"Only declared relative dynamic references are supported: '{raw}'.");
        var target = Normalize(path.Substring(0, path.LastIndexOf('/') + 1) + relative);
        var resource = Read(target).AsObject();
        if (!resourceIds.TryGetValue(target, out var id))
        {
            id = resource["$id"]?.GetValue<string>() ?? "https://openapimediator.invalid/resource/" + resourceIds.Count;
            if (!Uri.TryCreate(id, UriKind.Absolute, out var uri) || uri.Fragment.Length != 0 || resourceIds.ContainsValue(id))
                throw new FormatException($"Duplicate or invalid schema resource identifier '{id}'.");
            resourceIds.Add(target, id);
            var copy = resource.DeepClone().AsObject();
            copy["$id"] = id;
            var schemas = (document["components"] ??= new JsonObject())["schemas"] ??= new JsonObject();
            var name = "DynamicResource" + resourceIds.Count;
            while (schemas.AsObject().ContainsKey(name)) name += "_";
            schemas[name] = copy;
            Walk(copy, target, "schema", depth + 1);
        }
        obj["$dynamicRef"] = id + (parts.Length == 2 ? "#" + parts[1] : "");
    }

    private void Walk(JsonNode? node, string path, string context, int depth)
    {
        cancellation.ThrowIfCancellationRequested();
        if (--remaining < 0 || depth > 96) throw new FormatException("Reference expansion limit exceeded.");
        if (node is JsonArray array)
        {
            foreach (var value in array) Walk(value, path, context == "parameters" ? "item" : context, depth + 1);
            return;
        }
        if (node is not JsonObject obj) return;
        var map = context is "properties" or "schemas" or "paths" or "responses" or "headers"
            or "content" or "patternProperties" or "dependentSchemas" or "$defs" or "securitySchemes"
            or "requestBodies" or "callbacks" or "pathItems" or "links" or "webhooks" or "parameters";
        foreach (var pair in obj.ToArray())
        {
            if (!map && (pair.Key.StartsWith("x-", StringComparison.OrdinalIgnoreCase)
                || pair.Key is "example" or "default" or "const" or "enum" or "value" or "security"
                || pair.Key == "examples" && pair.Value is JsonArray)) continue;
            var key = map ? context is "schemas" or "properties" or "patternProperties" or "dependentSchemas" or "$defs"
                ? "schema" : "item" : pair.Key;
            Walk(pair.Value, path, key, depth + 1);
        }
        if (map) return;
        if (obj["$dynamicRef"] is JsonValue dynamicReference && dynamicReference.GetValue<string>() is { } targetRef &&
            !targetRef.StartsWith("#", StringComparison.Ordinal))
            ImportDynamic(obj, path, targetRef, depth);
        if (obj["$ref"] is not JsonValue reference) return;
        var raw = reference.GetValue<string>();
        if ((path == entry || resourceIds.ContainsKey(path)) && raw.StartsWith("#", StringComparison.Ordinal)) return;
        var split = raw.Split(['#'], 2);
        var relative = Uri.UnescapeDataString(split[0]);
        if (relative.StartsWith("/", StringComparison.Ordinal) || relative.IndexOfAny([':', '\\', '?', '\0']) >= 0)
            throw new FormatException($"Only declared relative references are supported: '{raw}'.");
        var target = relative.Length == 0 ? path : Normalize(path.Substring(0, path.LastIndexOf('/') + 1) + relative);
        var pointer = split.Length == 1 ? "" : Uri.UnescapeDataString(split[1]);
        if (pointer.Length != 0 && !pointer.StartsWith("/", StringComparison.Ordinal))
            throw new FormatException($"Expected a JSON pointer in '{raw}'.");
        var segments = pointer.Split('/').Skip(1).Select(p => p.Replace("~1","/").Replace("~0","~")).ToArray();
        JsonNode? source = Read(target);
        foreach (var part in segments)
            source = source switch
            {
                JsonObject o => o[part],
                JsonArray a when int.TryParse(part, out int i) && i >= 0 && i < a.Count => a[i],
                _ => null
            };
        if (source == null) throw new FormatException($"Missing pointer '{pointer}' in '{target}'.");
        if (target == entry && pointer.StartsWith("/components/", StringComparison.Ordinal))
        {
            obj["$ref"] = "#" + pointer;
            return;
        }
        var id = (target, pointer);
        if (context is "schema" or "items" or "allOf" or "anyOf" or "oneOf" or "additionalProperties"
            or "if" or "then" or "else" or "not" or "prefixItems" or "contains" or "propertyNames")
        {
            if (!imported.TryGetValue(id, out var local))
            {
                var schemas = (document["components"] ??= new JsonObject())["schemas"] ??= new JsonObject();
                var name = segments.LastOrDefault() ?? Path.GetFileNameWithoutExtension(target);
                name = new string(name.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
                if (name.Length == 0 || char.IsDigit(name[0])) name = "Schema" + name;
                var unique = name;
                for (var n = 2; schemas.AsObject().ContainsKey(unique); n++) unique = name + n;
                imported[id] = local = "#/components/schemas/" + unique;
                var copy = source.DeepClone();
                schemas[unique] = copy;
                Walk(copy, target, "schema", depth + 1);
            }
            obj["$ref"] = local;
            return;
        }
        if (!expanding.Add(id)) throw new FormatException($"Circular reference '{raw}' in '{path}'.");
        var replacement = source.DeepClone().AsObject();
        Walk(replacement, target, context, depth + 1);
        obj.Remove("$ref");
        foreach (var property in replacement)
            if (!obj.ContainsKey(property.Key)) obj[property.Key] = property.Value?.DeepClone();
        expanding.Remove(id);
    }
}
