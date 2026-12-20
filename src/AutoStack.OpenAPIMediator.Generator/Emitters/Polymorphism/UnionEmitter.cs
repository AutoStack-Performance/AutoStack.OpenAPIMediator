using AutoStack.OpenAPIMediator.Generator.Emitters.Models;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Polymorphism;

internal static class UnionEmitter
{
    private static string? Literal(IOpenApiSchema item) => item.Const ??
        (item.Enum is { Count: 1 } && item.Enum[0] is { } value && value.GetValueKind() == System.Text.Json.JsonValueKind.String
            ? value.GetValue<string>() : null);

    private static string? Tag(IOpenApiSchema obj, string key) =>
        obj.Required?.Contains(key) == true && obj.Properties?.TryGetValue(key, out var field) == true &&
        Kind(field) == JsonSchemaType.String && !AllowsNull(field) ? Literal(field) : null;

    internal static string? TagKey(IOpenApiSchema[] objects) =>
        objects.Length > 1 && objects.All(o => Kind(o) == JsonSchemaType.Object)
            ? objects[0].Required?.OrderBy(k => k, StringComparer.Ordinal)
                .FirstOrDefault(k => objects.Select(o => Tag(o, k)).OfType<string>()
                    .Distinct(StringComparer.Ordinal).Count() == objects.Length)
            : null;

    internal static string Emit(ModelPipeline models, string name, IOpenApiSchema schema, IOpenApiSchema[] cases, bool input)
    {
        var reads = new List<string>();
        var writes = new List<string>();
        var types = new List<string>();
        string declaration;
        string otherwise = "throw new JsonException(\"Invalid " + name + " case.\")";
        if (schema.Discriminator is { } discriminator)
        {
            string key = discriminator.PropertyName ?? throw new ContractError(204, "Missing discriminator property.");
            var fallback = discriminator.DefaultMapping?.Reference.Id;
            string? fallbackType = null;
            var seen = new HashSet<string>();
            foreach (var item in cases)
            {
                if (item is not OpenApiSchemaReference reference || reference.RecursiveTarget is not { } target)
                    throw new ContractError(204, "Use named object cases.");
                var id = reference.Reference.Id!;
                var mappings = discriminator.Mapping?.Where(m => m.Value.Reference.Id == id).Select(m => m.Key).ToArray() ?? [];
                var tag = mappings.FirstOrDefault() ?? id;
                var field = target.Properties?.TryGetValue(key, out var property) == true ? property : null;
                var literal = field?.Const ?? (field?.Enum?.Count == 1 ? field.Enum[0]?.GetValue<string>() : null);
                var isFallback = fallback == id;
                if (mappings.Length > 1 || !seen.Add(tag) ||
                    !isFallback && (literal != tag || target.Required?.Contains(key) != true))
                    throw new ContractError(204, $"Expected unique required discriminator '{key}' equal to '{tag}' in {id}.");
                if (target.Properties?.Keys.Any(p => p != key && Pascal(p) == "DiscriminatorValue") == true)
                    throw new ContractError(201, $"Reserved discriminator member on {id}.");
                var child = Pascal(Options(target, "name")["name"]?.GetValue<string>() ?? id);
                models.Derive(child, name);
                var type = models.Named(target, child, () => RecordEmitter.Emit(models, child, target, input, name,
                    isFallback ? null : key, fallback != null && !isFallback ? tag : null));
                if (isFallback) fallbackType = type;
                if (fallback == null && models.Run.Wants("BindingMetadata"))
                    models.UnionMetadata.Add((name, key, tag, type, false));
                reads.Add($"{Quote(tag)} => payload.Deserialize<{type}>(Info<{type}>(options))!,");
                writes.Add($"case {type} item: JsonSerializer.Serialize(writer, item, Info<{type}>(options)); break;");
                types.Add($"{type} => {Quote(tag)},");
            }
            if (discriminator.Mapping?.Keys.Any(k => !seen.Contains(k)) == true)
                throw new ContractError(204, $"Unknown mapping in {name}.");
            if (fallback != null && fallbackType == null)
                throw new ContractError(204, $"Default mapping must reference a case of {name}.");
            if (fallbackType != null) otherwise = $"payload.Deserialize<{fallbackType}>(Info<{fallbackType}>(options))!";
            declaration = fallbackType != null ? $"public closed partial record {name};" : $$"""
                public closed partial record {{name}}
                {
                    [JsonPropertyName({{Quote(key)}})]
                    public string DiscriminatorValue => this switch { {{string.Join("\n", types)}} };
                }
                """;
            reads.Insert(0, $$"""
                if (payload.ValueKind != JsonValueKind.Object) throw new JsonException();
                int count = payload.EnumerateObject().Count(p => string.Equals(p.Name, {{Quote(key)}}, StringComparison.OrdinalIgnoreCase));
                if (count > 1 || (count == 1 && !payload.TryGetProperty({{Quote(key)}}, out _))) throw new JsonException();
                if (count == 1 && payload.GetProperty({{Quote(key)}}).ValueKind != JsonValueKind.String) throw new JsonException();
                return (count == 0 ? null : payload.GetProperty({{Quote(key)}}).GetString()) switch {
                """);
        }
        else
        {
            var tokens = new HashSet<string>();
            var strings = cases.Where(c => Kind(c) == JsonSchemaType.String).ToArray();
            if (strings.Length > 1)
            {
                // Only combine UUIDs with literals outside the UUID language.
                var literals = strings.Where(s => Literal(s) != null && s.Format == null).ToArray();
                if (strings.Length != 2 || literals.Length != 1 ||
                    strings.Count(s => s.Format == "uuid" && s.Const == null && s.Enum == null) != 1 ||
                    Guid.TryParse(Literal(literals[0]), out _))
                    throw new ContractError(203, $"Cannot distinguish string cases of {name}.");
            }
            var objects = cases.Where(c => Kind(c) == JsonSchemaType.Object).ToArray();
            var tagKey = TagKey(objects);
            foreach (var item in cases)
            {
                var type = models.TypeOf(item, name + "Case" + types.Count, input);
                if (models.Run.Wants("BindingMetadata") && schema.AnyOf is { Count: > 0 } &&
                    tagKey != null && objects.Length == cases.Length)
                    models.UnionMetadata.Add((name, tagKey, Tag(item, tagKey)!, type, true));
                var token = Kind(item) switch
                {
                    JsonSchemaType.String => "JsonValueKind.String",
                    JsonSchemaType.Boolean => "JsonValueKind.True or JsonValueKind.False",
                    JsonSchemaType.Integer or JsonSchemaType.Number => "JsonValueKind.Number",
                    JsonSchemaType.Array => "JsonValueKind.Array",
                    JsonSchemaType.Object => "JsonValueKind.Object",
                    _ => throw new ContractError(203, $"Unsupported union case in {name}.")
                };
                if (token == "JsonValueKind.String" && strings.Length > 1)
                    token += Literal(item) is { } literal
                        ? $" when payload.GetString() == {Quote(literal)}"
                        : " when payload.TryGetGuid(out _)";
                if (token == "JsonValueKind.Object" && tagKey != null)
                {
                    var tag = "tag" + types.Count;
                    token += $" when payload.TryGetProperty({Quote(tagKey)}, out var {tag}) && " +
                        $"{tag}.ValueKind == JsonValueKind.String && {tag}.GetString() == {Quote(Tag(item, tagKey)!)}";
                }
                else if (token == "JsonValueKind.Object" && objects.Length > 1)
                {
                    // Every other case must reject this required key. This proves disjointness.
                    var key = item.Required?.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault(k =>
                        item.Properties?.ContainsKey(k) == true && objects.All(other =>
                            ReferenceEquals(item, other) || !other.AdditionalPropertiesAllowed &&
                            other.Properties?.Keys.Any(p => string.Equals(p, k, StringComparison.OrdinalIgnoreCase)) != true));
                    if (key == null) throw new ContractError(203, $"Cannot distinguish object cases of {name}.");
                    token += $" when payload.TryGetProperty({Quote(key)}, out _)";
                }
                if (!tokens.Add(token) || types.Contains(type))
                    throw new ContractError(203, $"Ambiguous union '{name}'. Supply a discriminator.");
                types.Add(type);
                reads.Add($"{token} => payload.Deserialize<{type}>(Info<{type}>(options))!,");
                writes.Add($"case {type} item: JsonSerializer.Serialize(writer, item, Info<{type}>(options)); break;");
            }
            declaration = $"public union {name}({string.Join(", ", types)});";
            reads.Insert(0, "return payload.ValueKind switch {");
        }

        return $$"""
            [JsonConverter(typeof({{name}}Converter))]
            {{declaration}}
            public sealed class {{name}}Converter : JsonConverter<{{name}}>
            {
                private static global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> Info<T>(JsonSerializerOptions options) =>
                    (global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>)options.GetTypeInfo(typeof(T));

                public override {{name}} Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
                {
                    using var doc = JsonDocument.ParseValue(ref reader);
                    var payload = doc.RootElement;
                    {{string.Join("\n", reads)}}
                        _ => {{otherwise}}
                    };
                }
                public override void Write(Utf8JsonWriter writer, {{name}} value, JsonSerializerOptions options)
                {
                    switch (value)
                    {
                        {{string.Join("\n", writes)}}
                        default: throw new JsonException("Invalid {{name}} case.");
                    }
                }
            }
            """;
    }
}
