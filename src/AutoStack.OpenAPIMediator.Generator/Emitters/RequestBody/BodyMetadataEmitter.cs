using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.RequestBody;

internal sealed class BodyMetadataEmitter : IEmitter<HandlerSource, HandlerContext>
{
    public HandlerContext Emit(HandlerSource source, HandlerContext context, CancellationToken cancellationToken)
    {
        var body = source.Parameters.SingleOrDefault(p => p.Media != null);
        return body == null ? context : context.Configure(RequestBodyEmitter.Metadata(body))
            .Append(RequestBodyEmitter.Guards(body).ToArray());
    }
}
