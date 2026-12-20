using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Emitters.Mediator;
using AutoStack.OpenAPIMediator.Generator.Pipeline;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AutoStack.OpenAPIMediator.Generator.Finalizers;

internal static class EndpointFinalizer
{
    // Short statements avoid repeatedly binding one deeply nested fluent call
    // while the route analyzer examines the generated metadata literals.
    private static string Registration(ExpressionSyntax mapping, bool split)
    {
        if (!split) return $"var endpoint = {mapping};";
        var statements = new Stack<string>();
        while (mapping is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call
               && access.Expression is InvocationExpressionSyntax inner)
        {
            statements.Push($"endpoint = endpoint.{access.Name}{call.ArgumentList};");
            mapping = inner;
        }
        statements.Push($"var endpoint = {mapping};");
        return string.Join("\n", statements);
    }

    internal static void Write(DocumentPipeline run, string message, string messageName, HandlerContext context,
        HandlerSource source, string result, int cacheSeconds)
    {
        var hooks = new List<string>();
        if (source.Construct)
        {
            if (source.Custom("Message"))
                throw new ContractError(106, $"Choose Construct or Message for {message}.");
            var parameters = string.Join(", ", source.Parameters.Select(p => $"{p.Type} {p.Name}"));
            hooks.Add($"private readonly record struct BoundRequest({parameters});");
            hooks.Add(source.Custom("ConstructAsync")
                ? $"private static partial ValueTask<{source.MessageType}> CreateMessageAsync(BoundRequest request, HttpContext http, global::Mediator.ISender sender, CancellationToken ct);"
                : $"private static partial {source.MessageType} CreateMessage(BoundRequest request, HttpContext http);");
        }
        if (source.Custom("Message"))
            hooks.Add($"private static partial {source.MessageType} MapMessage({source.MessageType} message, HttpContext http);");
        var dispatchSignature = $"private static partial ValueTask<{result}> DispatchAsync({source.MessageType} message, HttpContext http, global::Mediator.ISender sender, CancellationToken ct);";
        if (source.Custom("Dispatch")) hooks.Add(dispatchSignature);
        DispatchHook? candidate = null;
        if (run.DeferEndpoints && !source.Custom("Dispatch") && !source.Responses.Streaming && !source.Parameters.Any(p => p.StreamUpload))
            candidate = new(run.Namespace + ".Endpoints." + message + "Endpoint", dispatchSignature);
        if (source.Custom("Response"))
            hooks.Add($"private static partial ValueTask<IResult> MapResponseAsync({result} result, HttpContext http, CancellationToken ct);");
        if (source.Custom("MessageResponse"))
            hooks.Add($"private static partial ValueTask<IResult> MapResponseAsync({source.MessageType} message, {result} result, HttpContext http, CancellationToken ct);");
        if (hooks.Count > 0 && (source.Responses.Streaming || source.Parameters.Any(p => p.StreamUpload)))
            throw new ContractError(106, $"Custom hooks cannot replace stream lifetime management for {message}.");
        var cache = "";
        if (cacheSeconds > 0)
        {
            run.UsesUserCache = true;
            cache = $"{run.Name}EndpointRegistration.ConfigureUserCache(endpoint, {cacheSeconds});";
        }
        run.Add("Endpoints", message + "Endpoint", $$"""
            internal static partial class {{message}}Endpoint
            {
                internal static void Map(IEndpointRouteBuilder group)
                {
                    {{Registration(context.Mapping, run.DeferEndpoints)}}
                    {{cache}}
                    Configure(endpoint);
                }

                static partial void Configure(RouteHandlerBuilder endpoint);
                {{string.Join("\n", hooks)}}

                private static async Task<IResult> HandleAsync(
                    {{context.Signature}}
                    HttpContext http, [FromServices] global::Mediator.ISender sender, CancellationToken ct)
                {
                    {{string.Join("\n", context.Statements)}}
                }
            }
            """, $$"""
                using WireJson = global::{{run.Namespace}}.{{run.Name}}JsonContext;
                using EndpointRegistration = global::{{run.Namespace}}.{{run.Name}}EndpointRegistration;
                using System.Xml.Linq;
                using System.Text.Json.Nodes;
                using System.Threading;
                using System.Threading.Tasks;
                using System.Globalization;
                using Microsoft.AspNetCore.Mvc;
                using Microsoft.AspNetCore.Http;
                using Microsoft.AspNetCore.Builder;
                using Microsoft.AspNetCore.Routing;
                [assembly: global::System.Reflection.AssemblyMetadata("OpenApiMediator.Message", "{{messageName}}")]
                [assembly: global::System.Reflection.AssemblyMetadata({{Quote("OpenApiMediator.Endpoint." + run.EndpointNamePrefix + source.Operation.Operation.OperationId)}}, "{{messageName}}")]
                """, dispatch: candidate);
    }
}
