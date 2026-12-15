using System.Net.Http;
using Microsoft.OpenApi;

namespace AutoStack.OpenAPIMediator.Core;

/// <summary>Navigation context for one operation. Treat the shared OpenAPI graph as read-only.</summary>
public sealed record OperationContext(
    OpenApiDocument Document,
    string Path,
    IOpenApiPathItem PathItem,
    HttpMethod Method,
    OpenApiOperation Operation)
{
    public static IEnumerable<OperationContext> Enumerate(OpenApiDocument document,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (document.Paths is null) yield break;

        foreach (var path in document.Paths.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (path.Value.Operations is not { } operations) continue;
            foreach (var entry in operations.OrderBy(p => p.Key.Method, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return new(document, path.Key, path.Value, entry.Key, entry.Value);
            }
        }
    }

    // The reader preserves both scopes. An operation can override a path parameter by (name, in).
    public IEnumerable<IOpenApiParameter> GetEffectiveParameters()
    {
        var local = Operation.Parameters;
        if (PathItem.Parameters is { } inherited)
        {
            foreach (var parameter in inherited)
            {
                if (local?.Any(p => p.In == parameter.In && p.Name == parameter.Name) != true)
                    yield return parameter;
            }
        }
        if (local is null) yield break;
        foreach (var parameter in local) yield return parameter;
    }
}
