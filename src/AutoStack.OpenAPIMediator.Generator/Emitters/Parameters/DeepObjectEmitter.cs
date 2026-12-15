using AutoStack.OpenAPIMediator.Generator.Emitters.Models;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;

// Emit a decoder per distinct schema. No reflection or type discovery at request time.
internal sealed class DeepObjectEmitter
{
    private readonly Dictionary<IOpenApiSchema, string> names = [];
    private readonly List<string> readers = [];
    private const string Rows = "List<(string[] Path, string Value)>";

    internal string Read(IOpenApiSchema schema)
    {
        var root = Reader(schema);
        return $$"""
            var entries = new {{Rows}}();
            foreach (var field in map)
            {
                var path = field.Key.Split("][", StringSplitOptions.None);
                if (path.Length > 64 || path.Any(s => s.Length == 0 || s.Contains('[') || s.Contains(']')))
                    throw new JsonException();
                foreach (var value in field.Value) entries.Add((path, value ?? ""));
            }
            {{string.Join("\n", readers)}}
            var node = {{root}}(entries, 0);
            """;
    }

    private string Reader(IOpenApiSchema schema)
    {
        if (names.TryGetValue(schema, out var existing)) return existing;
        string name = "ReadPart" + names.Count;
        names.Add(schema, name);
        var body = Kind(schema) switch
        {
            JsonSchemaType.Object => Object(schema),
            JsonSchemaType.Array when schema.Items is { } items => Array(items),
            _ => $$"""
                if (rows.Count != 1 || rows[0].Path.Length != depth) throw new JsonException();
                return {{FormValueEmitter.Node(schema, "rows[0].Value")}}!;
                """
        };
        readers.Add($"static JsonNode {name}({Rows} rows, int depth) {{ {body} }}");
        return name;
    }

    private string Object(IOpenApiSchema schema)
    {
        var arms = RecordEmitter.Properties(schema, true)
            .Select(p => $"{Quote(p.Wire)} => {Reader(p.Schema)}(group.ToList(), depth + 1),").ToArray();
        var fallback = schema.AdditionalPropertiesAllowed && schema.AdditionalProperties is { } extra
            ? Reader(extra) + "(group.ToList(), depth + 1)"
            : schema.AdditionalPropertiesAllowed ? "null" : "throw new JsonException()";
        return $$"""
            if (rows.Any(r => r.Path.Length <= depth)) throw new JsonException();
            var obj = new JsonObject();
            foreach (var group in rows.GroupBy(r => r.Path[depth], StringComparer.Ordinal))
            {
                JsonNode? child = group.Key switch
                {
                    {{string.Join("\n", arms)}}
                    _ => {{fallback}}
                };
                if (child != null) obj.Add(group.Key, child);
            }
            return obj;
            """;
    }

    private string Array(IOpenApiSchema items)
    {
        var item = Reader(items);
        return $$"""
            var array = new JsonArray();
            if (rows.All(r => r.Path.Length == depth))
            {
                foreach (var row in rows) array.Add({{item}}([row], depth));
                return array;
            }
            if (rows.Any(r => r.Path.Length <= depth)) throw new JsonException();
            var groups = rows.GroupBy(r => r.Path[depth], StringComparer.Ordinal).ToDictionary(g => g.Key);
            for (int i = 0; i < groups.Count; i++)
            {
                if (!groups.TryGetValue(i.ToString(global::System.Globalization.CultureInfo.InvariantCulture), out var group))
                    throw new JsonException();
                array.Add({{item}}(group.ToList(), depth + 1));
            }
            return array;
            """;
    }
}
