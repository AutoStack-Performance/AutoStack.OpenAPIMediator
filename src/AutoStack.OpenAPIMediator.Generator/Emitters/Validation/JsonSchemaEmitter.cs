using System.Text.Json.Nodes;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Validation;

internal static class JsonSchemaEmitter
{
    internal static bool Needed(IOpenApiSchema root)
    {
        var seen = new HashSet<IOpenApiSchema>();
        bool Visit(IOpenApiSchema? schema)
        {
            if (schema is OpenApiSchemaReference { Reference.DynamicRef: not null }) return true;
            if (schema is OpenApiSchemaReference reference) schema = reference.RecursiveTarget;
            if (schema is not OpenApiSchema s || !seen.Add(s)) return false;
            if (s.Schema?.ToString() is { Length: > 0 } dialect && dialect != "https://json-schema.org/draft/2020-12/schema" &&
                dialect != "https://spec.openapis.org/oas/3.1/dialect/base" && dialect != "https://spec.openapis.org/oas/3.2/dialect/base")
                return true;
            if (s.UniqueItems == true && s.Items is { } element && Kind(element) is JsonSchemaType.Object or JsonSchemaType.Array)
                return true;
            if (s.DynamicRef != null || s.DependentRequired?.Count > 0 || s.PatternProperties?.Count > 0 ||
                s.Not != null || s.If != null || s.Then != null || s.Else != null ||
                s.PropertyNames != null || s.DependentSchemas?.Count > 0 || s.Contains != null ||
                s.MinContains != null || s.MaxContains != null || !s.UnevaluatedProperties ||
                s.UnevaluatedPropertiesSchema != null ||
                s.UnrecognizedKeywords?.Keys.Any(k => k is "unevaluatedItems" or "prefixItems") == true) return true;
            if (s.Discriminator == null && (s.AnyOf is { Count: > 0 } ? s.AnyOf : s.OneOf) is { Count: > 1 } arms &&
                (s.AnyOf is { Count: > 0 } || arms.Any(a => Kind(a) != JsonSchemaType.Object || a.AdditionalPropertiesAllowed ||
                    a.Required?.Any(key => arms.All(other => ReferenceEquals(a, other) || other.Properties?.ContainsKey(key) != true)) != true)) &&
                arms.Where(a => a.Type != JsonSchemaType.Null).GroupBy(a =>
                    Kind(a) == JsonSchemaType.Integer ? JsonSchemaType.Number : Kind(a)).Any(g => g.Count() > 1) &&
                Polymorphism.UnionEmitter.TagKey(arms.ToArray()) == null &&
                !(arms.Count == 2 && arms.Any(a => a.Format == "uuid") &&
                  arms.Any(a => a.Const is { } c && !Guid.TryParse(c, out _)))) return true;
            return Visit(s.Items) || Visit(s.AdditionalProperties) || s.Properties?.Values.Any(Visit) == true ||
                s.AllOf?.Any(Visit) == true || s.AnyOf?.Any(Visit) == true || s.OneOf?.Any(Visit) == true;
        }
        return Visit(root);
    }

    internal static (string Validator, string Type) Emit(DocumentPipeline run, OperationContext source, string name, string media)
    {
        var root = run.SourceDocument;
        JsonNode Resolve(JsonNode node)
        {
            var seen = new HashSet<string>();
            while (node is JsonObject obj && obj["$ref"]?.GetValue<string>() is { } pointer)
            {
                if (!pointer.StartsWith("#/", StringComparison.Ordinal) || !seen.Add(pointer))
                    throw new ContractError(210, $"Unsupported schema reference '{pointer}'.");
                node = root;
                foreach (var segment in pointer.Substring(2).Split('/'))
                    node = node[segment.Replace("~1", "/").Replace("~0", "~")] ??
                        throw new ContractError(3, $"Missing '{pointer}'.");
            }
            return node;
        }
        var path = Resolve(root["paths"]![source.Path]!);
        var operation = path[source.Method.Method.ToLowerInvariant()] ?? path["additionalOperations"]?[source.Method.Method];
        var request = Resolve(operation!["requestBody"]!);
        var schema = Resolve(Resolve(request["content"]![media]!)["schema"]!).DeepClone().AsObject();
        var imported = new HashSet<string>();
        var anchors = new HashSet<string>();
        var dynamicTargets = new List<string>();
        var resources = root["components"]?["schemas"]?.AsObject()
            .Where(p => p.Value is JsonObject item && item["$id"] != null)
            .ToLookup(p => p.Value!["$id"]!.GetValue<string>(), StringComparer.Ordinal);
        void Visit(JsonNode? node, string resource = "")
        {
            run.Cancellation.ThrowIfCancellationRequested();
            if (node is JsonArray array) foreach (var item in array) Visit(item, resource);
            if (node is not JsonObject obj) return;
            if (obj["$id"] is JsonValue identifier) resource = identifier.GetValue<string>();
            anchors.Add(resource);
            if (obj["$dynamicAnchor"] is JsonValue anchor) anchors.Add(resource + "#" + anchor.GetValue<string>());
            if (obj["$anchor"] is JsonValue fixedAnchor) anchors.Add(resource + "#" + fixedAnchor.GetValue<string>());
            if (obj["$dynamicRef"] is JsonValue target)
            {
                var uri = target.GetValue<string>();
                if (uri.StartsWith("#", StringComparison.Ordinal)) uri = resource + uri;
                var id = uri.Split('#')[0];
                if (id != resource && resources != null && imported.Add("resource:" + id))
                {
                    var matches = resources[id].ToArray();
                    if (matches.Length != 1)
                        throw new ContractError(210, $"Missing or ambiguous schema resource '{id}'.");
                    var copy = matches[0].Value!.DeepClone();
                    var defs = (schema["$defs"] ??= new JsonObject()).AsObject();
                    var key = "resource." + matches[0].Key;
                    while (defs.ContainsKey(key)) key += "_";
                    defs.Add(key, copy);
                    Visit(copy);
                }
                dynamicTargets.Add(uri);
            }
            if (obj["$ref"] is JsonValue value)
            {
                var pointer = value.GetValue<string>();
                const string prefix = "#/components/schemas/";
                if (pointer.StartsWith(prefix, StringComparison.Ordinal))
                {
                    string key = "component." + pointer.Substring(prefix.Length);
                    if (imported.Add(key))
                    {
                        var copy = Resolve(obj).DeepClone();
                        (schema["$defs"] ??= new JsonObject()).AsObject().Add(key, copy);
                        Visit(copy);
                    }
                    obj["$ref"] = "#/$defs/" + key;
                }
                else if (!pointer.StartsWith("#", StringComparison.Ordinal))
                    throw new ContractError(4, "Only local schema references are permitted.");
            }
            foreach (var child in obj.ToArray())
                if (child.Key is not ("examples" or "example" or "enum" or "const" or "default")) Visit(child.Value, resource);
        }
        Visit(schema);
        if (dynamicTargets.Any(t => !anchors.Contains(t)))
            throw new ContractError(210, "A dynamic reference needs a matching anchor in a declared schema resource.");
        var registrations = new List<string>();
        if (schema["$schema"]?.GetValue<string>() is { } dialect && resources != null &&
            resources[dialect].FirstOrDefault().Value is JsonObject meta && meta["$vocabulary"] is JsonObject vocabulary)
        {
            foreach (var pair in vocabulary)
            {
                if (!Uri.TryCreate(pair.Key, UriKind.Absolute, out _) || pair.Value is not JsonValue value || !value.TryGetValue<bool>(out var required))
                    throw new ContractError(210, "A vocabulary requires an absolute URI and a boolean requirement.");
                if (required)
                    registrations.Add($"if (!global::Json.Schema.VocabularyRegistry.IsKnown(new Uri({Quote(pair.Key)}))) throw new InvalidOperationException({Quote("Register required vocabulary " + pair.Key)});");
            }
            registrations.Add($"options.SchemaRegistry.Register(global::Json.Schema.JsonSchema.FromText({Quote(meta.ToJsonString())}));");
        }
        var projection = new Polymorphism.SchemaProjectionEmitter(run, schema);
        var type = projection.Emit(name + "Request");
        var helper = name + "Schema";
        if (run.Wants("Endpoints"))
            run.Add("Endpoints", helper, $$"""
                internal static class {{helper}}
                {
                    private static readonly global::Json.Schema.JsonSchema Schema =
                        global::Json.Schema.JsonSchema.FromText({{Quote(schema.ToJsonString())}});

                    {{projection.Source}}
                    internal static bool Accepts(JsonElement input) => Matches(Schema, input);
                    private static bool Matches(global::Json.Schema.JsonSchema rule, JsonElement input)
                    {
                        var node = global::System.Text.Json.Nodes.JsonNode.Parse(input.GetRawText());
                        var options = new global::Json.Schema.EvaluationOptions
                        {
                            EvaluateAs = global::Json.Schema.SpecVersion.Draft202012,
                            OutputFormat = global::Json.Schema.OutputFormat.Flag,
                            RequireFormatValidation = true
                        };
                        {{string.Join("\n", registrations)}}
                        return rule.Evaluate(node, options).IsValid;
                    }
                }
                """);
        return (helper, type);
    }
}
