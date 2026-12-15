using System.Text.Json.Nodes;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Documentation;

// Optional managed export. No reader or exporter dependencies in native APIs.
internal static class ExportEmitter
{
    internal static void Emit(DocumentPipeline run, OpenApiDocument document)
    {
        using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        var writer = new OpenApiJsonWriter(output);
        document.SerializeAsV32(writer);
        var source = JsonNode.Parse(output.ToString())!.AsObject();
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var operation in OperationContext.Enumerate(document, run.Cancellation).Concat(Routing.HookEmitter.Receivers(document)))
        {
            if (Options(operation.Operation, "name", "kind", "generate", "authorization", "route", "upload")["generate"]?.GetValue<bool>() == false) continue;
            foreach (var group in operation.Operation.Security ?? document.Security ?? [])
                foreach (var scheme in group.Keys) used.Add(scheme.Reference.Id!);
        }
        if (source["components"] is JsonObject components)
        {
            if (components["securitySchemes"] is JsonObject security)
            {
                // Component aliases must be pointers, even though requirements use bare scheme names.
                foreach (var key in used.ToArray())
                {
                    var alias = key;
                    var chain = new HashSet<string>();
                    while (security[alias] is JsonObject definition && definition["$ref"] is JsonValue value && chain.Add(alias))
                    {
                        const string prefix = "#/components/securitySchemes/";
                        alias = value.GetValue<string>();
                        if (alias.StartsWith(prefix, StringComparison.Ordinal)) alias = alias.Substring(prefix.Length);
                        definition["$ref"] = prefix + alias;
                        used.Add(alias);
                    }
                }
                foreach (var key in security.Select(s => s.Key).Where(k => !used.Contains(k)).ToArray()) security.Remove(key);
            }
            foreach (var part in components)
            {
                if (part.Key == "securitySchemes" || part.Value is not JsonObject map) continue;
                foreach (var pair in map.ToArray())
                {
                    map.Remove(pair.Key);
                    map[run.Name + "." + pair.Key] = pair.Value;
                }
            }
        }
        void Rewrite(JsonNode? node)
        {
            run.Cancellation.ThrowIfCancellationRequested();
            if (node is JsonArray list)
                foreach (var item in list) Rewrite(item);
            if (node is not JsonObject obj) return;
            foreach (var pair in obj.ToArray())
            {
                if (pair.Key is "x-security-cases" or "x-application-token-cases" or "x-openapi-mediator")
                {
                    obj.Remove(pair.Key);
                    continue;
                }
                if (pair.Key == "unrecognizedKeywords" && pair.Value is JsonObject unknown)
                {
                    obj.Remove(pair.Key);
                    Rewrite(unknown);
                    foreach (var keyword in unknown) obj[keyword.Key] = keyword.Value?.DeepClone();
                    continue;
                }
                if (pair.Key is "example" or "value" or "enum") continue;
                if ((pair.Key == "$ref" || obj.Parent is JsonObject parent && parent["mapping"] == obj)
                    && pair.Value is JsonValue literal && literal.TryGetValue<string>(out var reference)
                    && reference.StartsWith("#/components/", StringComparison.Ordinal)
                    && !reference.StartsWith("#/components/securitySchemes/", StringComparison.Ordinal))
                {
                    var slash = reference.IndexOf('/', 13);
                    if (slash > 0) obj[pair.Key] = reference.Insert(slash + 1, run.Name + ".");
                }
                else Rewrite(pair.Value);
            }
        }
        Rewrite(source);
        var merges = new[] { "Schemas", "Responses", "Parameters", "Examples", "RequestBodies", "Headers", "Links",
            "Callbacks", "PathItems", "MediaTypes" }.Select(key =>
            $"if (components.{key} != null) foreach (var pair in components.{key}) (target.{key} ??= new Dictionary<string, IOpenApi{(key == "RequestBodies" ? "RequestBody" : key.Substring(0, key.Length - 1))}>()).Add(pair.Key, pair.Value);");
        run.Add("", run.Name + "Export", $$"""
            public static class {{run.Name}}Export
            {
                private sealed class Keywords : OpenApiVisitorBase
                {
                    public override void Visit(IOpenApiSchema model)
                    {
                        if (model is not OpenApiSchema { UnrecognizedKeywords: { Count: > 0 } keywords } schema) return;
                        schema.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                        foreach (var pair in keywords) schema.Extensions[pair.Key] = new JsonNodeExtension(pair.Value!);
                        schema.UnrecognizedKeywords = null;
                    }
                }

                public static OpenApiOptions With{{run.Name}}Contract(this OpenApiOptions options)
                {
                    {{(run.Is32 ? "if (options.OpenApiVersion != OpenApiSpecVersion.OpenApi3_2) throw new InvalidOperationException(\"This contract requires OpenAPI 3.2 export.\");" : "")}}
                    options.AddOperationTransformer((operation, context, ct) =>
                    {
                        var metadata = context.Description.ActionDescriptor.EndpointMetadata
                            .OfType<{{run.Name}}EndpointRegistration.Operation>().FirstOrDefault();
                        if (metadata != null) operation.OperationId = metadata.Id;
                        return Task.CompletedTask;
                    });
                    options.AddDocumentTransformer((document, context, ct) =>
                    {
                        ct.ThrowIfCancellationRequested();
                        var result = OpenApiDocument.Parse({{Quote(source.ToJsonString())}}, "json");
                        var contract = result.Document ?? throw new InvalidOperationException("Failed to load {{run.Name}} export metadata.");
                        new OpenApiWalker(new Keywords()).Walk(contract);
                        var byId = contract.Paths!.Values.Concat(contract.Webhooks?.Values ?? Enumerable.Empty<IOpenApiPathItem>()).SelectMany(path => path.Operations!.Values.Select(op => (path, op)))
                            .Where(item => item.op.OperationId != null).ToDictionary(item => item.op.OperationId!);
                        bool matched = false;
                        foreach (var path in document.Paths!.Values)
                        {
                            if (path.Operations == null) continue;
                            foreach (var pair in path.Operations.ToArray())
                            {
                                if (pair.Value.OperationId is not { } id || !byId.TryGetValue(id, out var item)) continue;
                                matched = true;
                                var op = item.op;
                                if (item.path.Parameters != null)
                                {
                                    op.Parameters ??= [];
                                    foreach (var parameter in item.path.Parameters)
                                        if (!op.Parameters.Any(p => p.In == parameter.In && p.Name == parameter.Name))
                                            op.Parameters.Add(parameter);
                                }
                                op.Security ??= contract.Security;
                                if (op.Security?.Count != 0 && contract.Extensions?.TryGetValue("x-roles", out var roles) == true)
                                    (op.Extensions ??= new Dictionary<string, IOpenApiExtension>()).TryAdd("x-roles", roles);
                                path.Operations[pair.Key] = op;
                            }
                        }
                        if (!matched) return Task.CompletedTask;
                        if (contract.Tags != null)
                            foreach (var tag in contract.Tags)
                            {
                                document.Tags ??= new HashSet<OpenApiTag>();
                                foreach (var old in document.Tags.Where(t => t.Name == tag.Name).ToArray()) document.Tags.Remove(old);
                                document.Tags.Add(tag);
                            }
                        if (contract.Webhooks != null)
                            foreach (var hook in contract.Webhooks)
                                (document.Webhooks ??= new Dictionary<string, IOpenApiPathItem>()).Add(hook.Key, hook.Value);
                        if (contract.Components is { } components)
                        {
                            var target = document.Components ??= new OpenApiComponents();
                            {{string.Join("\n", merges)}}
                            if (components.SecuritySchemes != null)
                                foreach (var scheme in components.SecuritySchemes)
                                {
                                    var security = target.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                                    var component = scheme.Value is OpenApiSecuritySchemeReference alias
                                        ? new OpenApiSecuritySchemeReference("#/components/securitySchemes/" + alias.Reference.Id, document)
                                        : scheme.Value;
                                    if (security.TryAdd(scheme.Key, component)) continue;
                                    var current = security[scheme.Key];
                                    if (current.Type != scheme.Value.Type || current.Scheme != scheme.Value.Scheme ||
                                        current.Name != scheme.Value.Name || current.In != scheme.Value.In)
                                        throw new InvalidOperationException("Conflicting OpenAPI security scheme " + scheme.Key);
                                    if (current.Flows is { } flows && scheme.Value.Flows is { } more)
                                    {
                                        flows.ClientCredentials ??= more.ClientCredentials;
                                        flows.AuthorizationCode ??= more.AuthorizationCode;
                                        flows.Implicit ??= more.Implicit;
                                        flows.Password ??= more.Password;
                                        flows.DeviceAuthorization ??= more.DeviceAuthorization;
                                    }
                                }
                        }
                        return Task.CompletedTask;
                    });
                    return options;
                }
            }
            """, """
                using global::Microsoft.AspNetCore.OpenApi;
                using global::Microsoft.OpenApi;
                using global::System.Threading.Tasks;
                """);
    }
}
