using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Responses;

internal sealed class ResultEmitter : IEmitter<HandlerSource, HandlerContext>
{
    public HandlerContext Emit(HandlerSource source, HandlerContext context, CancellationToken cancellationToken)
    {
        var upload = source.Parameters.Any(p => p.StreamUpload);
        var message = source.Construct ? "applicationMessage" : "message";
        var mapping = source.Custom("MessageResponse")
            ? $"return await MapResponseAsync({message}, result, http, ct);"
            : source.Custom("Response") ? "return await MapResponseAsync(result, http, ct);" : source.Responses.Translate(upload);
        var result = context.Configure(source.Responses.Metadata()).Append(mapping);
        return upload
            ? result.Append("} catch (BadHttpRequestException invalid) { if (http.Response.HasStarted) { http.Abort(); return global::Microsoft.AspNetCore.Http.Results.Empty; } http.Response.ContentType = null; return global::Microsoft.AspNetCore.Http.Results.StatusCode(invalid.StatusCode); }")
            : result;
    }
}
