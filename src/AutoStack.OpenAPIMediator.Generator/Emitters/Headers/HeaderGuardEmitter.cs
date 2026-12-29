using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Headers;

internal sealed class HeaderGuardEmitter : IEmitter<HandlerSource, HandlerContext>
{
    public HandlerContext Emit(HandlerSource source, HandlerContext context, CancellationToken cancellationToken)
    {
        // Check wire values before binding can join them into a single string.
        // Include headers owned by middleware, which have no message member.
        var index = 0;
        foreach (var p in source.Operation.GetEffectiveParameters().Where(p => p.In == ParameterLocation.Header))
        {
            if (p.Schema != null && Kind(p.Schema) == JsonSchemaType.Array) continue;
            var key = Quote(p.Name!);
            var values = "headerValues" + index++;
            // A proxy can fold repeated fields into one comma-separated list.
            // Object and JSON encodings can contain their own structural commas.
            var scalar = p.Schema != null ? Kind(p.Schema) != JsonSchemaType.Object
                : p.Content?.ContainsKey("text/plain") == true;
            var folded = scalar
                ? $" || ({values}[0]?.Contains(',') == true && http.Request.Headers.GetCommaSeparatedValues({key}).Length > 1)"
                : "";
            context = context.Append($"if (http.Request.Headers.TryGetValue({key}, out var {values}) && ({values}.Count != 1{folded})) return global::Microsoft.AspNetCore.Http.Results.BadRequest();");
        }
        return context;
    }
}
