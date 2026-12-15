using AutoStack.OpenAPIMediator.Core;
using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;
using AutoStack.OpenAPIMediator.Generator.Syntax;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Documentation;

internal sealed class DocumentationEmitter : IEmitter<OperationContext, EndpointContext>
{
    public EndpointContext Emit(OperationContext source, EndpointContext context, CancellationToken cancellationToken)
    {
        var mapping = context.Mapping;
        if (source.Operation.Summary is { Length: > 0 } summary)
            mapping = mapping.InvokeWithString("WithSummary", summary);
        if (source.Operation.Description is { Length: > 0 } description)
            mapping = mapping.InvokeWithString("WithDescription", description);

        return mapping == context.Mapping ? context : context with { Mapping = mapping };
    }
}
