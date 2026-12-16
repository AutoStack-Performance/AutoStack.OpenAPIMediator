using AutoStack.OpenAPIMediator.Core;
using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;
using AutoStack.OpenAPIMediator.Generator.Syntax;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Metadata;

internal sealed class OperationNameEmitter : IEmitter<OperationContext, EndpointContext>
{
    public EndpointContext Emit(OperationContext source, EndpointContext context, CancellationToken cancellationToken)
    {
        var id = source.Operation.OperationId;
        if (string.IsNullOrWhiteSpace(id))
            throw new InvalidOperationException("The endpoint pipeline requires a validated operation ID.");

        return context with { Mapping = context.Mapping.InvokeWithString("WithName", context.NamePrefix + id) };
    }
}
