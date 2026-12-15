using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Documentation;

internal sealed class OperationDocumentationEmitter : IEmitter<HandlerSource, HandlerContext>
{
    public HandlerContext Emit(HandlerSource source, HandlerContext context, CancellationToken cancellationToken)
    {
        var run = source.Models.Run;
        var registration = $"global::{run.Namespace}.{run.Name}EndpointRegistration";
        return context.Configure(ContractMetadataEmitter.Operation(source.Operation, registration));
    }
}
