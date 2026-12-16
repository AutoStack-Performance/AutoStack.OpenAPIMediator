using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Mediator;

internal static class MessageEmitter
{
    internal static void Emit(DocumentPipeline run, OpenApiOperation operation, List<Binding> parameters,
        string folder, string kind, string message, string responseType)
    {
        var members = string.Join(",\n", parameters.Select(p =>
            $"{p.Type} {p.Name}" + (p.Default == null ? "" : " = " + p.Default)));
        var construct = run.Conventions.Customize(operation.OperationId!, "Construct") ||
            run.Conventions.Customize(operation.OperationId!, "ConstructAsync");
        var constructor = parameters.Count == 0 || construct ? "" : "(" + members + ")";
        if (run.Wants(folder))
        {
            var contract = kind == "Command" && responseType == "global::Mediator.Unit" && construct
                ? "global::Mediator.ICommand" : $"global::Mediator.I{kind}<{responseType}>";
            run.Add(folder, message, $$"""
                {{Doc(operation.Description ?? operation.Summary)}}
                public sealed partial record {{message}}{{constructor}} : {{contract}};
                """, targetNamespace: run.Conventions.MessageNamespace(operation, folder),
                sharedMessage: run.Conventions.ApplicationResult(operation.OperationId!) != null);
        }
    }
}
