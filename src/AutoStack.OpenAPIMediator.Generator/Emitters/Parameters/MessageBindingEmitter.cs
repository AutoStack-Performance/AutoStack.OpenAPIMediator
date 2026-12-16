using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;

internal sealed class MessageBindingEmitter : IEmitter<HandlerSource, HandlerContext>
{
    public HandlerContext Emit(HandlerSource source, HandlerContext context, CancellationToken cancellationToken)
    {
        var binding = BindingEmitter.Handler(source.Construct ? "BoundRequest" : source.MessageType, source.Parameters);
        return context.Append(binding.Setup) with { Signature = binding.Signature };
    }
}
