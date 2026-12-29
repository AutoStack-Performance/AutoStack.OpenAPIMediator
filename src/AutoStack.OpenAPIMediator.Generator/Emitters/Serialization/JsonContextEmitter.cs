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

    // A mapped body still needs schema checks and model generation. Only the
    // application type is serialized. Custom converters need their hidden roots
    // even if we first encounter a union through a mapped body.
    private bool tracking = true;

    internal string WithTracking(bool enabled, Func<string> resolve)
    {
        var previous = tracking;
        tracking = enabled;
        try { return resolve(); }
        finally { tracking = previous; }
    }

    internal string Track(string type)
    {
        if (!tracking) return type;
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
        // A mapped application result can contain a nested type with the same simple name
        // as an unrelated wire type. Keep the property stable when another root is added.
        var attributes = types.Select(type => type.StartsWith("global::", StringComparison.Ordinal)
            ? $"[JsonSerializable(typeof({type}), TypeInfoPropertyName = {Quote(Property(type))})]"
            : $"[JsonSerializable(typeof({type}))]");
        run.Add("", name, $$"""
            [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata, AllowDuplicateProperties = false)]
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
                    {
                        options.SerializerOptions.AllowDuplicateProperties = false;
                        options.SerializerOptions.TypeInfoResolverChain.Insert(0, {{name}}.Default);
                    });
                    return services;
                }
            }
            """, "using global::System.Text.Json.Serialization.Metadata; using global::Microsoft.Extensions.DependencyInjection;");
    }

    private static string Property(string type)
    {
        var name = new System.Text.StringBuilder("Oam");
        foreach (var c in type.Substring("global::".Length))
        {
            if (char.IsLetterOrDigit(c)) name.Append(c);
            else name.Append('_').Append(((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        }
        return name.ToString();
    }
}
