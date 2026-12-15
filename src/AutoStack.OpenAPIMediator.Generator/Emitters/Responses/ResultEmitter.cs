using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Responses;

internal sealed class ResultEmitter : IEmitter<HandlerSource, HandlerContext>
{
    public HandlerContext Emit(HandlerSource source, HandlerContext context, CancellationToken cancellationToken)
    {
        var upload = source.Parameters.Any(p => p.StreamUpload);
        var result = context.Configure(source.Responses.Metadata()).Append(source.Responses.Translate(upload));
        return upload
            ? result.Append("} catch (BadHttpRequestException invalid) { if (http.Response.HasStarted) { http.Abort(); return global::Microsoft.AspNetCore.Http.Results.Empty; } http.Response.ContentType = null; return global::Microsoft.AspNetCore.Http.Results.StatusCode(invalid.StatusCode); }")
            : result;
    }
}
