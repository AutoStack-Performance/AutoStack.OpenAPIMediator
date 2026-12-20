using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Models;

internal static class RecordEmitter
{
    // Closed derived models can repeat inherited names with an unconstrained {} schema.
    private static bool IsPlaceholder(IOpenApiSchema schema)
    {
        if (schema is not OpenApiSchema { Type: null }) return false;
        using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        schema.SerializeAsV31(new OpenApiJsonWriter(output));
        return System.Text.Json.Nodes.JsonNode.Parse(output.ToString()) is System.Text.Json.Nodes.JsonObject { Count: 0 };
    }

    internal static IEnumerable<IOpenApiSchema> Parts(IOpenApiSchema schema, HashSet<IOpenApiSchema>? visiting = null)
    {
        ModelPipeline.CheckKeywords(schema, "object");
        visiting ??= [];
        if (!visiting.Add(schema)) throw new ContractError(207, "Cyclic allOf.");
        foreach (var part in schema.AllOf ?? [])
        {
            if (Kind(part) is not (0 or JsonSchemaType.Object))
                throw new ContractError(202, $"Expected an object in allOf, found {Kind(part)} ({part.Format}) within {Kind(schema)} ({schema.Format}).");
            foreach (var nested in Parts(part, visiting)) yield return nested;
        }
        visiting.Remove(schema);
        yield return schema;
    }

    internal static IEnumerable<(string Wire, IOpenApiSchema Schema, bool Required)> Properties(IOpenApiSchema schema, bool input)
    {
        var parts = Parts(schema).ToArray();
        var properties = parts.SelectMany(s => s.Properties ?? new Dictionary<string, IOpenApiSchema>())
            .GroupBy(p => p.Key, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
        if (parts.Any(s => !s.AdditionalPropertiesAllowed && (s.Properties?.Count ?? 0) != properties.Length))
            throw new ContractError(202, "Flattening this closed object changes additionalProperties.");
        var missing = parts.SelectMany(p => p.Required ?? Enumerable.Empty<string>()).FirstOrDefault(wire => properties.All(p => p.Key != wire));
        if (missing != null) throw new ContractError(206, $"Declare the property '{missing}' in properties before requiring it.");
        foreach (var group in properties)
        {
            foreach (var entry in group) ModelPipeline.CheckKeywords(entry.Value, group.Key);
            var definitions = group.Count() == 1 ? group.ToArray() : group.Where(p => !IsPlaceholder(p.Value)).ToArray();
            var property = definitions.Length == 0 ? group.First().Value : definitions[0].Value;
            if (definitions.Any(p => p.Value.Type != property.Type || p.Value.Format != property.Format ||
                p.Value.ReadOnly != property.ReadOnly || p.Value.WriteOnly != property.WriteOnly ||
                !ReferenceEquals(p.Value, property) && Kind(property) is JsonSchemaType.Array or JsonSchemaType.Object))
                throw new ContractError(202, $"Conflicting definitions for '{group.Key}'.");
            // Shared allOf properties must satisfy every bound.
            if (group.Max(p => p.Value.MinLength) > group.Min(p => p.Value.MaxLength) ||
                group.Select(p => p.Value.Const).Where(v => v != null).Distinct().Count() > 1)
                throw new ContractError(202, $"Empty intersection for '{group.Key}'.");
            if (property.ReadOnly && property.WriteOnly) throw new ContractError(208, $"Conflicting directions on {group.Key}.");
            if (input ? property.ReadOnly : property.WriteOnly) continue;
            yield return (group.Key, property, parts.Any(s => s.Required?.Contains(group.Key) == true));
        }
    }

    internal static bool CapturesExtra(IOpenApiSchema schema) =>
        schema.AdditionalProperties != null || (schema.MinProperties != null || schema.MaxProperties != null) &&
        Parts(schema).All(part => part.AdditionalPropertiesAllowed);

    internal static string Emit(ModelPipeline models, string name, IOpenApiSchema schema, bool input,
        string? parent = null, string? discriminator = null, string? literalTag = null)
    {
        var members = new List<string>();
        var names = new HashSet<string> { name };
        if (literalTag != null)
        {
            names.Add("DiscriminatorValue");
            members.Add($"[JsonPropertyName({Quote(discriminator!)})] public string DiscriminatorValue => {Quote(literalTag)};");
        }
        foreach (var (wire, property, required) in Properties(schema, input))
        {
            if (wire == discriminator) continue;
            var member = Pascal(wire);
            if (!names.Add(member)) throw new ContractError(201, $"Conflicting property {name}.{member}.");
            var type = models.TypeOf(property, name + member, input);
            bool nullable = type.EndsWith("?", StringComparison.Ordinal);
            if (models.Run.Wants("BindingMetadata"))
                models.MemberMetadata.Add((name, wire, property, nullable));
            string check = nullable ? "" : "if (value is null) throw new JsonException(" + Quote(wire + " cannot be null.") + ");";
            if (required)
            {
                // Value types already reject JSON null.
                if (!nullable && type is not ("string" or "Uri" or "byte[]") && !type.EndsWith("[]", StringComparison.Ordinal) &&
                    !type.StartsWith("Dictionary", StringComparison.Ordinal) &&
                    !(type.StartsWith("global::", StringComparison.Ordinal) && (Kind(property) == JsonSchemaType.Object ||
                        property.Discriminator != null || property.AllOf?.Any(s => Kind(s) is JsonSchemaType.Object or 0) == true))) check = "";
                members.Add($$"""
                    {{Doc(property.Description)}}[JsonPropertyName({{Quote(wire)}})]
                    {{(nullable ? "[JsonIgnore(Condition = JsonIgnoreCondition.Never)]" : "")}}
                    public required {{type}} {{member}} { get; init {{(check.Length == 0 ? ";" : "{ " + check + " field = value; }")}} }
                    """);
            }
            else
            {
                if (!names.Add(member + "Specified")) throw new ContractError(201, $"Conflicting presence property for {member}.");
                members.Add($$"""
                    [JsonIgnore] public bool {{member}}Specified { get; private init; }
                    {{Doc(property.Description)}}[JsonPropertyName({{Quote(wire)}})]
                    {{(nullable ? "" : "[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]")}}
                    public {{Optional(type)}} {{member}}
                    {
                        get;
                        init { {{check}} field = value; {{member}}Specified = true; }
                    }
                    """);
            }
        }
        if (CapturesExtra(schema))
        {
            if (!names.Add("AdditionalData")) throw new ContractError(201, $"Reserved member in {name}.");
            if (schema.AdditionalProperties != null) models.TypeOf(schema.AdditionalProperties, name + "Value", input);
            members.Add("[JsonExtensionData] public Dictionary<string, JsonElement> AdditionalData { get; init; } = new();");
        }
        string strict = Parts(schema).Any(p => !p.AdditionalPropertiesAllowed)
            ? "[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]" : "";
        return $$"""
            {{Doc(schema.Description)}}{{strict}}
            [JsonNumberHandling(JsonNumberHandling.Strict)]
            public sealed partial record {{name}}{{(parent == null ? "" : " : " + parent)}}
            {
                {{string.Join("\n", members)}}
            }
            """;
    }
}
