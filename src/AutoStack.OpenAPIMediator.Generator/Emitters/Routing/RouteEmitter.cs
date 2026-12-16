using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Routing;

internal static class RouteEmitter
{
    internal static HandlerContext Create(OperationContext source, string route, CancellationToken ct, string namePrefix = "", bool constrainUuidRoutes = false)
    {
        if (constrainUuidRoutes)
        {
            foreach (var parameter in source.GetEffectiveParameters())
            {
                if (parameter is { In: ParameterLocation.Path, Schema.Format: "uuid", Style: null or ParameterStyle.Simple })
                    route = route.Replace("{" + parameter.Name + "}", "{" + parameter.Name + ":guid}");
            }
        }
        var method = source.Method.Method;
        var map = SyntaxFactory.ParseExpression(method is not ("GET" or "POST" or "PUT" or "DELETE" or "PATCH")
            ? $"group.MapMethods({Quote(route)}, new[] {{ {Quote(source.Method.Method)} }}, HandleAsync)"
            : $"group.Map{Pascal(method.ToLowerInvariant())}({Quote(route)}, HandleAsync)");
        var endpoint = EndpointPipeline.Metadata.Execute(source, new EndpointContext(map, namePrefix), ct);
        return new(endpoint.Mapping, "", []);
    }

    internal static string RelativePath(string prefix, string path)
    {
        if (!path.StartsWith("/", StringComparison.Ordinal) || path.Contains("//") ||
            path.IndexOfAny(['?', '#', '*', '\\']) >= 0)
            throw new ContractError(104, $"Invalid route '{path}'.");
        var relative = prefix.Length > 0 && (path == prefix || path.StartsWith(prefix + "/", StringComparison.Ordinal))
            ? path.Substring(prefix.Length) : path;
        return relative.Length == 0 ? "/" : relative;
    }
}
