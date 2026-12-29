using AutoStack.OpenAPIMediator.Generator.Emitters.Authorization;
using AutoStack.OpenAPIMediator.Generator.Emitters.Headers;
using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Emitters.QueryParameters;
using AutoStack.OpenAPIMediator.Generator.Emitters.RequestBody;
using AutoStack.OpenAPIMediator.Generator.Emitters.Validation;
using AutoStack.OpenAPIMediator.Generator.Emitters.Mediator;
using AutoStack.OpenAPIMediator.Generator.Emitters.Responses;
using AutoStack.OpenAPIMediator.Core;
using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Emitters.Documentation;
using AutoStack.OpenAPIMediator.Generator.Emitters.Metadata;

namespace AutoStack.OpenAPIMediator.Generator.Pipeline;

internal static class EndpointPipeline
{
    internal static EmitterPipeline<OperationContext, EndpointContext> Metadata { get; } = new(
        new OperationNameEmitter(),
        new DocumentationEmitter(),
        new OperationMetadataEmitter());

    internal static EmitterPipeline<HandlerSource, HandlerContext> Handler { get; } = new(
        new PolicyEmitter(),
        new OperationDocumentationEmitter(),
        new HeaderGuardEmitter(),
        new QueryGuardEmitter(),
        new MessageBindingEmitter(),
        new BodyMetadataEmitter(),
        new RequestValidationEmitter(),
        new DispatchEmitter(),
        new ResultEmitter());
}
