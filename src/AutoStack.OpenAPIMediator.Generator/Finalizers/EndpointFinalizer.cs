using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Finalizers;

internal static class EndpointFinalizer
{
    internal static void Write(DocumentPipeline run, string message, string messageName, HandlerContext context)
    {
        run.Add("Endpoints", message + "Endpoint", $$"""
            internal static partial class {{message}}Endpoint
            {
                internal static void Map(IEndpointRouteBuilder group)
                {
                    {{context.Mapping}};
                }

                private static async Task<IResult> HandleAsync(
                    {{context.Signature}}
                    HttpContext http, [FromServices] global::Mediator.ISender sender, CancellationToken ct)
                {
                    {{string.Join("\n", context.Statements)}}
                }
            }
            """, $$"""
                using WireJson = global::{{run.Namespace}}.{{run.Name}}JsonContext;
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
                """);
    }
}
