using AutoStack.OpenAPIMediator.Generator.Emitters.Routing;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Responses;

// Only infer a different destination when both the route structure and the
// referenced schema identify the resource. Never infer relationships from verbs.
internal static class ResourcePath
{
    internal static string? Parent(OperationContext source, string prefix, IOpenApiSchema body)
    {
        if (source.Method.Method != "POST") return null;
        foreach (var path in Ancestors(source.Path))
        {
            if (!path.EndsWith("}", StringComparison.Ordinal) || Read(source, path) is not { } resource) continue;
            if (Same(body, resource) || body.Required!.Any(key =>
                body.Properties!.TryGetValue(key, out var property) && Same(property, resource)))
                return RouteEmitter.RelativePath(prefix, path);
        }
        return null;
    }

    internal static string? Collection(OperationContext source, string prefix, IOpenApiSchema body, int status)
    {
        if (source.Method.Method != "POST" || source.Document.Paths == null || body is not OpenApiSchemaReference) return null;
        foreach (var parent in Ancestors(source.Path))
        {
            if (status == 202)
            {
                // A retry of an accepted request returns the same acknowledgement as
                // the collection POST. Use its returned ID for the status resource.
                if (!parent.EndsWith("}", StringComparison.Ordinal) || Read(source, parent) == null) continue;
                var collection = parent.Substring(0, parent.LastIndexOf('/'));
                var create = Operation(source, collection, "POST");
                if (create?.Responses?.TryGetValue("202", out var response) == true &&
                    response.Headers?.Keys.Any(k => k.Equals("Location", StringComparison.OrdinalIgnoreCase)) == true &&
                    response.Content?.TryGetValue("application/json", out var media) == true && Same(body, media.Schema))
                    return RouteEmitter.RelativePath(prefix, collection);
                continue;
            }
            // A specialized create route can return the resource served by a sibling GET.
            var start = parent + "/{";
            var matches = source.Document.Paths.Keys.Where(path => path.StartsWith(start, StringComparison.Ordinal) &&
                path.EndsWith("}", StringComparison.Ordinal) && path.IndexOf('/', start.Length) < 0 &&
                Same(body, Read(source, path))).Take(2).Count();
            if (matches > 1) throw new ContractError(106, $"Ambiguous Location on {source.Operation.OperationId}. Specify x-location-template.");
            if (matches == 1) return RouteEmitter.RelativePath(prefix, parent);
        }
        return null;
    }

    private static IEnumerable<string> Ancestors(string path)
    {
        for (var slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/'))
        {
            path = path.Substring(0, slash);
            yield return path;
        }
    }

    private static bool Same(IOpenApiSchema left, IOpenApiSchema? right) =>
        left is OpenApiSchemaReference a && right is OpenApiSchemaReference b &&
        a.RecursiveTarget != null && ReferenceEquals(a.RecursiveTarget, b.RecursiveTarget);

    private static IOpenApiSchema? Read(OperationContext source, string path) =>
        Operation(source, path, "GET")?.Responses?.TryGetValue("200", out var response) == true &&
        response.Content?.TryGetValue("application/json", out var content) == true ? content.Schema : null;

    private static OpenApiOperation? Operation(OperationContext source, string path, string method)
    {
        if (source.Document.Paths?.TryGetValue(path, out var item) != true || item.Operations == null) return null;
        foreach (var pair in item.Operations)
            if (pair.Key.Method == method && pair.Value.Tags?.Any(tag =>
                source.Operation.Tags?.Any(owner => owner.Name == tag.Name) == true) == true) return pair.Value;
        return null;
    }
}
