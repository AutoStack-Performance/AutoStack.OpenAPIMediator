using System.Text.Json.Nodes;
using AutoStack.OpenAPIMediator.Generator.Emitters.Routing;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Documentation;

// Preserve the authored dialect, including keywords unknown to the OpenAPI reader.
// The native host only writes UTF-8 bytes. No reflection, runtime parsing or file access.
internal static class StaticDocumentEmitter
{
    internal static void Emit(DocumentPipeline run, OpenApiDocument document, string prefix)
    {
        var root = run.SourceDocument.DeepClone().AsObject();
        var paths = new JsonObject();
        var links = new Dictionary<string, string>(StringComparer.Ordinal);
        static string Pointer(string path) => "#/paths/" + path.Replace("~", "~0").Replace("/", "~1");
        foreach (var pair in root["paths"]?.AsObject() ?? new JsonObject())
        {
            run.Cancellation.ThrowIfCancellationRequested();
            if (pair.Key.StartsWith("x-", StringComparison.Ordinal)) { paths[pair.Key] = pair.Value?.DeepClone(); continue; }
            var item = pair.Value!.DeepClone().AsObject();
            if (item["$ref"]?.GetValue<string>() is { } reference && reference.StartsWith("#/", StringComparison.Ordinal))
            {
                JsonNode? target = root;
                foreach (var token in reference.Substring(2).Split('/'))
                    target = target?[token.Replace("~1", "/").Replace("~0", "~")];
                if (target is JsonObject pathItem)
                {
                    item.Remove("$ref");
                    foreach (var part in pathItem) if (!item.ContainsKey(part.Key)) item.Add(part.Key, part.Value?.DeepClone());
                }
            }
            bool enabled = false;
            void Filter(JsonObject container)
            {
                foreach (var entry in container.ToArray())
                {
                    if (entry.Value is not JsonObject op || !op.ContainsKey("responses")) continue;
                    if (op["x-openapi-mediator"]?["generate"]?.GetValue<bool>() == false) container.Remove(entry.Key);
                    else enabled = true;
                }
            }
            Filter(item);
            if (item["additionalOperations"] is JsonObject methods)
            {
                Filter(methods);
                if (methods.Count == 0) item.Remove("additionalOperations");
            }
            if (!enabled) continue;
            var path = prefix + RouteEmitter.RelativePath(prefix, pair.Key);
            links[Pointer(pair.Key)] = Pointer(path);
            paths[path] = item;
        }
        foreach (var receiver in HookEmitter.Receivers(document))
        {
            var hook = document.Webhooks!.First(h => ReferenceEquals(h.Value, receiver.PathItem));
            var method = receiver.Method.Method.ToLowerInvariant();
            var route = prefix + RouteEmitter.RelativePath(prefix, receiver.Path);
            var target = (paths[route] ??= new JsonObject()).AsObject();
            var source = root["webhooks"]![hook.Key]!;
            target[method] = source[method]!.DeepClone();
            // The receiver path owns the operation ID in the served document.
            source[method]!.AsObject().Remove("operationId");
            if (source["parameters"] != null) target["parameters"] = source["parameters"]!.DeepClone();
        }
        root["paths"] = paths;
        root["servers"] = new JsonArray(new JsonObject { ["url"] = "/" });
        void Rewrite(JsonNode? node)
        {
            if (node is JsonArray array) foreach (var child in array) Rewrite(child);
            if (node is not JsonObject obj) return;
            foreach (var pair in obj.ToArray())
            {
                if (pair.Key is "operationRef" or "$ref" && pair.Value is JsonValue literal &&
                    literal.TryGetValue<string>(out var pointer) && pointer.StartsWith("#/paths/", StringComparison.Ordinal))
                {
                    var slash = pointer.IndexOf('/', 8);
                    var key = slash < 0 ? pointer : pointer.Substring(0, slash);
                    if (links.TryGetValue(key, out var replacement)) obj[pair.Key] = replacement + pointer.Substring(key.Length);
                }
                else if (pair.Key is not ("example" or "examples" or "default" or "enum" or "const" or "value")) Rewrite(pair.Value);
            }
        }
        Rewrite(root);
        run.Add("", run.Name + "StaticOpenApi", $$"""
            public static class {{run.Name}}StaticOpenApi
            {
                private static readonly byte[] Content = global::System.Text.Encoding.UTF8.GetBytes({{Quote(root.ToJsonString())}});
                public static ReadOnlyMemory<byte> Document => Content;

                public static RouteHandlerBuilder Map{{run.Name}}OpenApi(this IEndpointRouteBuilder endpoints, string pattern = {{Quote("/openapi/" + run.Name + ".json")}}) =>
                    endpoints.MapGet(pattern, static () => global::Microsoft.AspNetCore.Http.Results.Bytes(Content, "application/json")).ExcludeFromDescription();
            }
            """, "using Microsoft.AspNetCore.Builder; using Microsoft.AspNetCore.Http; using Microsoft.AspNetCore.Routing;");
    }
}
