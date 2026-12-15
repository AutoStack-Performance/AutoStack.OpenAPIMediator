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
    JsonObject options, string route)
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
        run.Claim(102, run.Namespace + "." + folder + "." + Message);

        var policy = AuthorizationEmitter.Resolve(source, options, run);
        var parameters = BindingEmitter.Read(source, models, name, route);
        var responses = new ResponseEmitter(models, name, operation, source.Method.Method == "HEAD");
        var responseType = responses.Declare();
        MessageEmitter.Emit(run, operation, parameters, folder, responses.Streaming ? "Stream" + kind : kind, Message, responseType);
        if (!run.Wants("Endpoints")) return;
        string messageName = $"{run.Namespace}.{folder}.{Message}";
        var input = new HandlerSource(source, models, "global::" + messageName, parameters, responses, policy);
        var initial = RouteEmitter.Create(source, route, run.Cancellation);
        var context = EndpointPipeline.Handler.Execute(input, initial, run.Cancellation);
        EndpointFinalizer.Write(run, Message, messageName, context);
    }
}
