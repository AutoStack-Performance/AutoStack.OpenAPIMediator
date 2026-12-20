using System.Text.Json.Nodes;
using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Emitters.Authorization;
using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Emitters.Mediator;
using AutoStack.OpenAPIMediator.Generator.Emitters.Responses;
using AutoStack.OpenAPIMediator.Generator.Emitters.Routing;
using AutoStack.OpenAPIMediator.Generator.Finalizers;

namespace AutoStack.OpenAPIMediator.Generator.Pipeline;

internal sealed class OperationPipeline(DocumentPipeline run, ModelPipeline models, OperationContext source,
    JsonObject options, string prefix, string route)
{
    internal string Message { get; private set; } = "";

    internal void Execute()
    {
        var operation = source.Operation;
        var name = Pascal(options["name"]?.GetValue<string>() ?? operation.OperationId!);
        bool query = options["kind"]?.GetValue<string>() switch
        {
            "query" => true, "command" => false, null => source.Method.Method is "GET" or "HEAD" or "OPTIONS" or "QUERY" or "TRACE",
            _ => throw new ContractError(5, "Expected kind: query or command.")
        };
        var kind = query ? "Query" : "Command";
        var folder = kind == "Query" ? "Queries" : "Commands";
        Message = name.EndsWith(kind, StringComparison.Ordinal) ? name : name + kind;
        var id = operation.OperationId!;
        var applicationResult = run.Conventions.ApplicationResult(id);
        var asyncConstruction = run.Conventions.Customize(id, "ConstructAsync");
        if (asyncConstruction && run.Conventions.Customize(id, "Construct"))
            throw new ContractError(106, $"Choose either Construct or ConstructAsync for {id}.");
        var construct = asyncConstruction || run.Conventions.Customize(id, "Construct");
        var mapped = options["name"] == null ? run.Conventions.MessageName(id) : null;
        var declaration = mapped ?? Message;
        if (!declaration.EndsWith(kind, StringComparison.Ordinal))
            throw new ContractError(5, $"MessageName for {id} must end in {kind}.");

        var messageNamespace = run.Conventions.MessageNamespace(operation, folder, declaration);
        var policy = AuthorizationEmitter.Resolve(source, options, run);
        var parameters = BindingEmitter.Read(source, models, name, route);
        var responses = new ResponseEmitter(models, name, source, source.Method.Method == "HEAD", prefix, route, folder, messageNamespace);
        var messageResponse = run.Conventions.Customize(id, "MessageResponse");
        var customResponse = run.Conventions.Customize(id, "Response");
        var translate = !messageResponse && !customResponse;
        var wireResult = responses.Declare(parameters, applicationResult != null && translate);
        var inferred = applicationResult == null && run.Conventions.InferApplicationResults && responses.CanUseApplicationBody;
        var inferredShared = run.Conventions.InferApplicationResults &&
            wireResult is "global::Mediator.Unit" or "global::System.IO.Stream";
        var shareable = applicationResult != null || inferred || inferredShared || responses.HasOutcomes;
        var responseType = applicationResult == null ? wireResult : "global::" + applicationResult;
        var messageKind = responses.Streaming ? "Stream" + kind : kind;
        var signature = construct ? "custom" : "bound:" + string.Join("|", parameters.Select(p => $"{p.Type} {p.Name}={p.Default}"));
        run.Claim(102, messageNamespace + "." + declaration,
            shareable ? $"{messageKind}:{responseType}:{signature}" : null);
        if (messageResponse && customResponse)
            throw new ContractError(106, $"Choose either MessageResponse or Response for {id}.");
        if (translate && !responses.HasOutcomes && (inferred || applicationResult != null))
            responses.UseApplicationBody(responseType);
        MessageEmitter.Emit(run, operation, parameters, folder, messageKind, declaration, responseType, shareable, messageNamespace);
        if (!run.Wants("Endpoints")) return;
        string messageName = $"{messageNamespace}.{declaration}";
        var input = new HandlerSource(source, models, "global::" + messageName, parameters, responses, policy);
        var constrained = run.Conventions.ConstrainUuidRoutes(operation);
        var initial = RouteEmitter.Create(source, route, run.Cancellation, run.EndpointNamePrefix, constrained);
        var context = EndpointPipeline.Handler.Execute(input, initial, run.Cancellation);
        EndpointFinalizer.Write(run, Message, messageName, context, input, responseType, run.Conventions.UserCacheSeconds(declaration));
    }
}
