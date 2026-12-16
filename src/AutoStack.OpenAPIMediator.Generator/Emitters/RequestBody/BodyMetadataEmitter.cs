using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.RequestBody;

internal sealed class BodyMetadataEmitter : IEmitter<HandlerSource, HandlerContext>
{
    public HandlerContext Emit(HandlerSource source, HandlerContext context, CancellationToken cancellationToken)
    {
        var body = source.Parameters.SingleOrDefault(p => p.Media != null);
        if (body is null && source.Models.Run.RejectUnexpectedBody && source.Operation.Operation.RequestBody is null)
            return context.Append("""
                if (http.Features.Get<global::Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>()?.CanHaveBody
                    ?? (http.Request.ContentLength > 0 || http.Request.Headers.ContainsKey("Transfer-Encoding")))
                    return EndpointRegistration.ValidationError(http, new Dictionary<string, string[]>
                    {
                        ["input"] = ["This operation does not accept a request body."]
                    });
                """);
        return body == null ? context : context.Configure(RequestBodyEmitter.Metadata(body))
            .Append(RequestBodyEmitter.Guards(body).ToArray());
    }
}
