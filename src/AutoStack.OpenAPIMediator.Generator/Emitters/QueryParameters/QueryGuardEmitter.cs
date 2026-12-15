using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.QueryParameters;

internal sealed class QueryGuardEmitter : IEmitter<HandlerSource, HandlerContext>
{
    public HandlerContext Emit(HandlerSource source, HandlerContext context, CancellationToken cancellationToken)
    {
        return context.Append(QueryParameterEmitter.Guards(source.Parameters).ToArray());
    }
}
