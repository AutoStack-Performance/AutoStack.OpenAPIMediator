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
        var constructor = parameters.Count == 0 ? "" : "(" + members + ")";
        if (run.Wants(folder))
        {
            run.Add(folder, message, $$"""
                {{Doc(operation.Description ?? operation.Summary)}}
                public sealed partial record {{message}}{{constructor}} : global::Mediator.I{{kind}}<{{responseType}}>;
                """);
        }
    }
}
