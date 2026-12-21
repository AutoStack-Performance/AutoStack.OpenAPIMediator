using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Documentation;

// Augment ApiExplorer's bound parameters and response headers without replacing
// operations, body types, response statuses or media types.
internal static class BindingMetadataEmitter
{
    internal static void Emit(DocumentPipeline run, OpenApiDocument document, ModelPipeline models)
    {
        var cases = new List<string>();
        var responseShapes = new Dictionary<IOpenApiSchema, int>();
        var leaves = new Dictionary<string, int>(StringComparer.Ordinal);
        var shapeMethods = new List<string>();

        int ResponseShape(IOpenApiSchema schema)
        {
            run.Cancellation.ThrowIfCancellationRequested();
            if (schema is OpenApiSchemaReference reference && reference.RecursiveTarget is { } resolved)
                schema = resolved;
            if (responseShapes.TryGetValue(schema, out var existing)) return existing;
            // Share only terminal nodes. A recursive or composite shape keeps
            // its own identity for cycle detection during schema traversal.
            var leaf = schema.Items == null && schema.Properties is not { Count: > 0 } &&
                schema.AllOf is not { Count: > 0 } && schema.AnyOf is not { Count: > 0 };
            var limits = Schema(schema);
            if (leaf && leaves.TryGetValue(limits ?? "", out var shared)) return shared;
            var index = responseShapes.Count;
            responseShapes.Add(schema, index);
            if (leaf) leaves.Add(limits ?? "", index);
            var lines = new List<string>();
            if (limits != null)
                lines.Add($"Apply(target, {limits});");
            if (schema.Items != null)
                lines.Add($"Shape{ResponseShape(schema.Items)}(target.Items, visited);");
            foreach (var property in schema.Properties?.OrderBy(p => p.Key, StringComparer.Ordinal).AsEnumerable() ?? [])
                lines.Add($"Shape{ResponseShape(property.Value)}(Property(target, {Quote(property.Key)}), visited);");
            foreach (var part in schema.AllOf ?? [])
                lines.Add($"Shape{ResponseShape(part)}(target, visited);");
            foreach (var variant in schema.AnyOf ?? [])
            {
                // Only follow a branch that ApiExplorer independently identified by a literal.
                foreach (var field in variant.Properties?.OrderBy(p => p.Key, StringComparer.Ordinal).AsEnumerable() ?? [])
                {
                    if (field.Value.Enum is not { Count: 1 } values || values[0] is not System.Text.Json.Nodes.JsonValue literal ||
                        !literal.TryGetValue<string>(out var tag) || variant.Required?.Contains(field.Key) != true) continue;
                    lines.Add($"Shape{ResponseShape(variant)}(Branch(target, {Quote(field.Key)}, {Quote(tag)}), visited);");
                    break;
                }
            }
            shapeMethods.Add($$"""
                private static void Shape{{index}}(IOpenApiSchema? value, HashSet<(int, OpenApiSchema)> visited)
                {
                    if (Resolve(value) is not { } target || !visited.Add(({{index}}, target))) return;
                    {{string.Join("\n", lines)}}
                }
                """);
            return index;
        }
        foreach (var source in OperationContext.Enumerate(document, run.Cancellation))
        {
            var id = source.Operation.OperationId;
            if (id == null || Options(source.Operation, "name", "kind", "generate", "authorization", "route", "upload")["generate"]?.GetValue<bool>() == false)
                continue;
            var lines = new List<string>();
            var success = run.Conventions.Operation(id, 3) == null || source.Operation.Responses?.ContainsKey("200") == true ? "200" :
                source.Operation.Responses?.ContainsKey("202") == true ? "202" : "201";
            if (run.Conventions.ApplicationResult(id) != null &&
                source.Operation.Responses?.TryGetValue(success, out var ok) == true &&
                ok.Content?.TryGetValue("application/json", out var json) == true && json.Schema is { } body)
            {
                // The return type comes from the handler. Add declared validation limits
                // only to members ApiExplorer observed on this exact response.
                lines.Add($"Shape{ResponseShape(body)}(SuccessBody(operation, {Quote(success)}), new());");
            }
            foreach (var parameter in source.GetEffectiveParameters())
            {
                if (parameter.Name is not { } name || parameter.Schema is not { } schema || parameter.In is not { } location) continue;
                var middleware = location == ParameterLocation.Header && run.Conventions.MiddlewareHeader(name, id, false);
                var constraints = Schema(schema);
                if (!middleware && constraints == null) continue;
                lines.Add($"Parameter(operation, {Quote(name)}, ParameterLocation.{location}, {Flag(parameter.Required)}, {Flag(middleware)}, {constraints ?? "new OpenApiSchema()"});");
            }
            foreach (var response in source.Operation.Responses ?? [])
            foreach (var pair in response.Value.Headers?.OrderBy(h => h.Key, StringComparer.Ordinal).AsEnumerable() ?? [])
            {
                if (pair.Value.Schema is not { } schema || Schema(schema) is not { } expression) continue;
                lines.Add($"Header(operation, {Quote(response.Key)}, {Quote(pair.Key)}, {Flag(pair.Value.Required)}, {expression});");
            }
            if (lines.Count != 0)
                cases.Add($"case {Quote(id)}:\n{string.Join("\n", lines)}\nbreak;");
        }
        var mappings = new List<string>();
        foreach (var pair in models.EnumModels.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (Schema(pair.Value) is { } constraints)
            {
                var type = models.Full(pair.Key);
                mappings.Add($"if (type == typeof({type}) || type == typeof({type}?)) Apply(schema, {constraints});");
                // A custom enum converter can leave ApiExplorer without item metadata.
                // Only fill that gap for arrays of the exact generated enum.
                mappings.Add($"if (type == typeof({type}[]) && schema.Items == null) schema.Items = {constraints};");
            }
        }
        foreach (var group in models.MemberMetadata.GroupBy(m => m.Name).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            run.Cancellation.ThrowIfCancellationRequested();
            var members = group.Select(m =>
                $"Member(schema, {Quote(m.Wire)}, {Flag(m.Nullable)}, {Schema(m.Schema) ?? "null"});");
            mappings.Add($"if (type == typeof({models.Full(group.Key)})) {{ {string.Join("\n", members)} }}");
        }
        var unions = new List<string>();
        foreach (var group in models.UnionMetadata.GroupBy(m => m.Parent))
        {
            var children = group.Select(m => $"({Quote(m.Tag)}, typeof({m.Child}))");
            unions.Add($"if (type == typeof({models.Full(group.Key)})) return DescribeUnion(schema, context, ct, {Flag(group.First().AnyOf)}, {Quote(group.First().Key)}, [{string.Join(", ", children)}]);");
        }
        var describeAccess = run.HasSchemePolicy ? """
            else if (context.Document is { } document && attributes.OfType<global::AutoStack.OpenAPIMediator.Generated.SecurityMetadata>().SingleOrDefault() is { } security)
                DescribeAccess(operation, document, security);
            """ : "";
        run.Add("", run.Name + "BindingMetadata", $$"""
            public static class {{run.Name}}BindingMetadata
            {
                public static OpenApiOptions With{{run.Name}}BindingMetadata(this OpenApiOptions options)
                {
                    options.AddSchemaTransformer((schema, context, ct) =>
                    {
                        ct.ThrowIfCancellationRequested();
                        var type = context.JsonTypeInfo.Type;
                        {{string.Join("\n", unions)}}
                        {{string.Join("\n", mappings)}}
                        return Task.CompletedTask;
                    });
                    options.AddOperationTransformer((operation, context, ct) =>
                    {
                        ct.ThrowIfCancellationRequested();
                        var attributes = context.Description.ActionDescriptor.EndpointMetadata;
                        var metadata = attributes
                            .OfType<{{run.Name}}EndpointRegistration.Operation>().SingleOrDefault();
                        if (metadata is null) return Task.CompletedTask;
                        operation.OperationId = metadata.Id;
                        if (attributes.OfType<global::Microsoft.AspNetCore.Authorization.IAllowAnonymous>().Any())
                            operation.Security = [];
                        {{describeAccess}}
                        switch (metadata.Id)
                        {
                            {{string.Join("\n", cases)}}
                            default: break;
                        }
                        return Task.CompletedTask;
                    });
                    return options;
                }

                {{SecurityMetadataEmitter.Emit(run, document)}}

                private sealed record CasePath(string Id, CasePath? Parent);
                private static readonly global::System.Threading.AsyncLocal<CasePath?> ActiveCase = new();
                private static bool Building(string id)
                {
                    for (var node = ActiveCase.Value; node != null; node = node.Parent)
                        if (node.Id == id) return true;
                    return false;
                }

                private static async Task DescribeUnion(OpenApiSchema schema, OpenApiSchemaTransformerContext context,
                    global::System.Threading.CancellationToken ct, bool anyOf, string key, (string Tag, Type Type)[] cases)
                {
                    if (schema.OneOf is { Count: > 0 } || schema.AnyOf is { Count: > 0 } || context.Document == null) return;
                    schema.Type = anyOf ? null : JsonSchemaType.Object;
                    var alternatives = new List<IOpenApiSchema>();
                    if (anyOf) schema.AnyOf = alternatives;
                    else schema.OneOf = alternatives;
                    var mapping = new Dictionary<string, OpenApiSchemaReference>(StringComparer.Ordinal);
                    foreach (var (tag, type) in cases)
                    {
                        var id = type.FullName ?? type.Name;
                        if (context.Document.Components?.Schemas?.ContainsKey(id) != true && !Building(id))
                        {
                            // A tagged case can itself contain this union. Emit a reference on re-entry.
                            var previous = ActiveCase.Value;
                            ActiveCase.Value = new CasePath(id, previous);
                            try
                            {
                                var child = await context.GetOrCreateSchemaAsync(type, null, ct);
                                if (child.Properties?.TryGetValue(key, out var field) == true && field is OpenApiSchema literal)
                                {
                                    literal.Enum = [global::System.Text.Json.Nodes.JsonValue.Create(tag)!];
                                    (child.Required ??= new HashSet<string>()).Add(key);
                                }
                                context.Document.AddComponent(id, child);
                            }
                            finally
                            {
                                ActiveCase.Value = previous;
                            }
                        }
                        var reference = new OpenApiSchemaReference(id, context.Document);
                        mapping.Add(tag, reference);
                        alternatives.Add(reference);
                    }
                    if (!anyOf) schema.Discriminator = new OpenApiDiscriminator { PropertyName = key, Mapping = mapping };
                }

                private static void Parameter(OpenApiOperation operation, string name, ParameterLocation location,
                    bool required, bool middleware, OpenApiSchema constraints)
                {
                    var comparison = location == ParameterLocation.Header ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                    var existing = operation.Parameters?.FirstOrDefault(p => p.In == location && string.Equals(p.Name, name, comparison));
                    if (existing == null && middleware)
                    {
                        (operation.Parameters ??= []).Add(new OpenApiParameter { Name = name, In = location, Required = required, Schema = constraints });
                    }
                    else if (existing?.Schema is OpenApiSchema target)
                    {
                        if (constraints.Enum is { Count: > 0 } && target.Type == JsonSchemaType.String)
                            target.Type = constraints.Type;
                        Apply(target, constraints);
                    }
                }

                private static void Member(OpenApiSchema schema, string name, bool nullable, OpenApiSchema? constraints)
                {
                    if (schema.Properties?.TryGetValue(name, out var item) != true || item is not OpenApiSchema target) return;
                    // An optional CLR property may be nullable solely to represent omission.
                    // RecordEmitter rejects explicit null for these members in the init accessor.
                    if (!nullable)
                    {
                        // .NET 11 wraps nullable component references after schema transformers run.
                        target.Metadata?.Remove("x-is-nullable-property");
                        if (target.Type.HasValue) target.Type &= ~JsonSchemaType.Null;
                        if (target.OneOf is { Count: 2 } alternatives &&
                            alternatives.FirstOrDefault(a => a.Type == JsonSchemaType.Null || a.Enum is [null]) is { } nil)
                            alternatives.Remove(nil);
                    }
                    if (nullable && constraints?.Enum is [null])
                    {
                        // The component already admits null. A second null branch in oneOf
                        // would make that single legal value match two alternatives.
                        target.Metadata?.Remove("x-is-nullable-property");
                        target.Type = constraints.Type | JsonSchemaType.Null;
                    }
                    if (constraints != null) Apply(target, constraints);
                }

                private static void Apply(OpenApiSchema target, OpenApiSchema constraints)
                {
                    if (target.Type.HasValue && constraints.Type.HasValue && (target.Type & constraints.Type) == 0 &&
                        !(target.Type == JsonSchemaType.Integer && constraints.Type == JsonSchemaType.Number)) return;
                    target.Format ??= constraints.Format;
                    target.MinLength ??= constraints.MinLength;
                    target.MaxLength ??= constraints.MaxLength;
                    target.Minimum ??= constraints.Minimum;
                    target.Maximum ??= constraints.Maximum;
                    if (constraints.ExclusiveMinimum != null) target.ExclusiveMinimum ??= constraints.ExclusiveMinimum;
                    if (constraints.ExclusiveMaximum != null) target.ExclusiveMaximum ??= constraints.ExclusiveMaximum;
                    target.Pattern ??= constraints.Pattern;
                    target.Default ??= constraints.Default;
                    target.Enum ??= constraints.Enum;
                    target.MinItems ??= constraints.MinItems;
                    target.MaxItems ??= constraints.MaxItems;
                    if (constraints.Items is OpenApiSchema items && target.Items is OpenApiSchema actual)
                        Apply(actual, items);
                }

                private static IOpenApiSchema? SuccessBody(OpenApiOperation operation, string status)
                {
                    if (operation.Responses?.TryGetValue(status, out var response) != true ||
                        response?.Content?.TryGetValue("application/json", out var media) != true) return null;
                    return media?.Schema;
                }

                private static IOpenApiSchema? Property(OpenApiSchema target, string name) =>
                    target.Properties?.TryGetValue(name, out var property) == true ? property : null;

                private static OpenApiSchema? Branch(OpenApiSchema target, string key, string tag)
                {
                    foreach (var option in target.AnyOf ?? [])
                    {
                        if (Resolve(option) is { } child && Property(child, key)?.Enum is [global::System.Text.Json.Nodes.JsonValue value] &&
                            value.TryGetValue<string>(out var label) && label == tag) return child;
                    }
                    return null;
                }

                private static OpenApiSchema? Resolve(IOpenApiSchema? value)
                {
                    var schema = value is OpenApiSchemaReference reference ? reference.RecursiveTarget as OpenApiSchema : value as OpenApiSchema;
                    if (schema?.OneOf is { Count: 2 } variants && variants.FirstOrDefault(v => v is OpenApiSchemaReference) is OpenApiSchemaReference member &&
                        variants.Any(v => v.Type == JsonSchemaType.Null || v.Enum is [null]))
                        return member.RecursiveTarget as OpenApiSchema;
                    return schema;
                }

                {{string.Join("\n", shapeMethods)}}

                private static void Header(OpenApiOperation operation, string status, string name, bool required, OpenApiSchema schema)
                {
                    if (operation.Responses?.TryGetValue(status, out var item) != true || item is not OpenApiResponse response) return;
                    response.Headers ??= new Dictionary<string, IOpenApiHeader>(StringComparer.OrdinalIgnoreCase);
                    if (!response.Headers.Keys.Contains(name, StringComparer.OrdinalIgnoreCase))
                        response.Headers.Add(name, new OpenApiHeader { Required = required, Schema = schema });
                }
            }
            """, """
                using global::Microsoft.AspNetCore.OpenApi;
                using global::Microsoft.OpenApi;
                using global::System.Threading.Tasks;
                """);
    }

    private static string Flag(bool value) => value ? "true" : "false";

    private static string? Schema(IOpenApiSchema schema)
    {
        if (schema.AllOf is { Count: 1 } && schema.AllOf[0] is OpenApiSchemaReference scalar &&
            scalar.Type is JsonSchemaType.String or JsonSchemaType.Number or JsonSchemaType.Integer)
            schema = scalar;
        if ((schema.Type & ~JsonSchemaType.Null) == JsonSchemaType.Array)
        {
            var bounds = new List<string> { "Type = JsonSchemaType.Array" };
            if (schema.MinItems != null) bounds.Add($"MinItems = {schema.MinItems}");
            if (schema.MaxItems != null) bounds.Add($"MaxItems = {schema.MaxItems}");
            if (schema.Items is { Type: JsonSchemaType.String or JsonSchemaType.Integer or JsonSchemaType.Number } item &&
                Schema(item) is { } element)
                bounds.Add("Items = " + element);
            return "new OpenApiSchema { " + string.Join(", ", bounds) + " }";
        }
        if (schema.Type is not { } type || (type & ~JsonSchemaType.Null) is not (JsonSchemaType.Integer or
            JsonSchemaType.Number or JsonSchemaType.Boolean or JsonSchemaType.String)) return null;
        var assignments = new List<string> { $"Type = JsonSchemaType.{type & ~JsonSchemaType.Null}" };
        if (schema.Format != null) assignments.Add("Format = " + Quote(schema.Format));
        if (schema.MinLength != null) assignments.Add($"MinLength = {schema.MinLength}");
        if (schema.MaxLength != null) assignments.Add($"MaxLength = {schema.MaxLength}");
        if (schema.Minimum != null) assignments.Add("Minimum = " + Quote(schema.Minimum));
        if (schema.Maximum != null) assignments.Add("Maximum = " + Quote(schema.Maximum));
        if (schema.ExclusiveMinimum != null) assignments.Add("ExclusiveMinimum = " + Quote(schema.ExclusiveMinimum));
        if (schema.ExclusiveMaximum != null) assignments.Add("ExclusiveMaximum = " + Quote(schema.ExclusiveMaximum));
        if (schema.Pattern != null) assignments.Add("Pattern = " + Quote(schema.Pattern));
        if (schema.Default != null) assignments.Add("Default = global::System.Text.Json.Nodes.JsonNode.Parse(" + Quote(schema.Default.ToJsonString()) + ")");
        if (schema.Enum is { Count: > 0 } values)
            assignments.Add("Enum = [" + string.Join(", ", values.Select(v =>
                v == null || JsonNullSentinel.IsJsonNullSentinel(v) ? "null!" :
                "global::System.Text.Json.Nodes.JsonNode.Parse(" + Quote(v.ToJsonString()) + ")!")) + "]");
        return "new OpenApiSchema { " + string.Join(", ", assignments) + " }";
    }
}
