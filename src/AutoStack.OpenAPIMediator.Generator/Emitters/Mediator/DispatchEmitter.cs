using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Mediator;

internal sealed class DispatchEmitter : IEmitter<HandlerSource, HandlerContext>
{
    public HandlerContext Emit(HandlerSource source, HandlerContext context, CancellationToken cancellationToken)
    {
        if (source.Parameters.Any(p => p.StreamUpload))
        {
            if (source.Responses.Streaming)
                return context.Append(source.Responses.Negotiate(), "try { var result = sender.CreateStream(message, ct);");
            return context.Append("try { var result = await sender.Send(message, ct); if (!finishedUpload) throw new InvalidOperationException(\"Consume the entire upload before returning.\");");
        }
        return source.Responses.Streaming
            ? context.Append(source.Responses.Negotiate(), "var result = sender.CreateStream(message, ct);")
            : context.Append("var result = await sender.Send(message, ct);");
    }
}
