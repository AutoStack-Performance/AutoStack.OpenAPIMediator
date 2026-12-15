using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Serialization;

// Discover roots while resolving the contract. A custom converter hides its
// alternatives from System.Text.Json's own traversal, so include those too.
internal sealed class JsonContextEmitter
{
    private readonly SortedSet<string> types = new(StringComparer.Ordinal);

    private readonly HashSet<string> valueTypes = new(StringComparer.Ordinal)
    {
        "bool", "int", "long", "decimal", "float", "double", "Guid", "DateOnly", "TimeOnly", "DateTimeOffset", "JsonElement"
    };

    internal void ValueType(string name) => valueTypes.Add(name);

    internal string Track(string type)
    {
        // Nullable<T> is its own serialization root. The reference-type annotation
        // is not a distinct type and cannot appear at the top level of typeof().
        var underlying = type.TrimEnd('?');
        types.Add(underlying);
        if (type != underlying && valueTypes.Contains(underlying)) types.Add(type);
        return type;
    }

    internal void Emit(DocumentPipeline run)
    {
        var name = run.Name + "JsonContext";
        var attributes = types.Select(type => $"[JsonSerializable(typeof({type}))]");
        run.Add("", name, $$"""
            [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
            [JsonSerializable(typeof(global::Microsoft.AspNetCore.Mvc.ProblemDetails))]
            [JsonSerializable(typeof(global::Microsoft.AspNetCore.Http.HttpValidationProblemDetails))]
            {{string.Join("\n", attributes)}}
            internal sealed partial class {{name}} : JsonSerializerContext
            {
                internal static JsonTypeInfo<T> Info<T>() =>
                    (JsonTypeInfo<T>)(Default.GetTypeInfo(typeof(T)) ??
                        throw new NotSupportedException($"Missing JSON metadata for {typeof(T)}."));

                internal static JsonElement Element<T>(T value) =>
                    JsonSerializer.SerializeToElement(value, Info<T>());
            }

            public static class {{run.Name}}JsonRegistration
            {
                public static IServiceCollection Add{{run.Name}}Json(this IServiceCollection services)
                {
                    services.ConfigureHttpJsonOptions(options =>
                        options.SerializerOptions.TypeInfoResolverChain.Insert(0, {{name}}.Default));
                    return services;
                }
            }
            """, "using global::System.Text.Json.Serialization.Metadata; using global::Microsoft.Extensions.DependencyInjection;");
    }
}
