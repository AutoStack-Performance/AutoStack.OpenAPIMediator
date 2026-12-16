using System.Globalization;
using System.Text.Json;
using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.QueryParameters;

internal static class QueryParameterEmitter
{
    internal static IEnumerable<string> Guards(IEnumerable<Binding> parameters)
    {
        foreach (var p in parameters.Where(x => x.Source == ParameterLocation.Query))
        {
            string query = $"http.Request.Query[{Quote(p.Wire)}]";
            if (Kind(p.Schema) != JsonSchemaType.Array)
            {
                // RDG maps an empty optional scalar to null. Only absence may select a default.
                // Test the single lookup for both duplicate and empty values.
                var empty = p.Type.TrimEnd('?') == "string" ? "" : " or [null or \"\"]";
                yield return $"if ({query} is {{ Count: > 1 }}{empty}) return global::Microsoft.AspNetCore.Http.Results.BadRequest();";
            }
            else if (p.Required)
                yield return $"if ({query}.Count == 0) return global::Microsoft.AspNetCore.Http.Results.BadRequest();";
        }
    }

    internal static string? Default(IOpenApiSchema schema, string type, string wire)
    {
        if (schema.Default is not { } node) return null;
        var json = node.ToJsonString();
        if (node.GetValueKind() == JsonValueKind.Number &&
            decimal.TryParse(json, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            bool Violates(string? limit, Func<decimal, bool> test) =>
                decimal.TryParse(limit, NumberStyles.Float, CultureInfo.InvariantCulture, out var bound) && test(bound);
            if (Violates(schema.Minimum, min => number < min) || Violates(schema.Maximum, max => number > max) ||
                Violates(schema.ExclusiveMinimum, min => number <= min) || Violates(schema.ExclusiveMaximum, max => number >= max) ||
                schema.MultipleOf is { } step && number % step != 0)
                throw new ContractError(110, $"Default for {wire} violates its constraints.");
        }
        if (schema.Enum?.Count > 0)
        {
            if (!schema.Enum.Any(v => v?.ToJsonString() == json)) throw new ContractError(110, $"Invalid default for {wire}.");
            bool numeric = Kind(schema) is JsonSchemaType.Integer or JsonSchemaType.Number;
            if (numeric && type.StartsWith("global::", StringComparison.Ordinal))
                return $"({type.TrimEnd('?')})({json}L)";
            return type.TrimEnd('?') + "." + Enums.EnumEmitter.Member(numeric ? json : node.GetValue<string>(), numeric);
        }
        return (type, node.GetValueKind()) switch
        {
            ("string", JsonValueKind.String) => Quote(node.GetValue<string>()),
            ("bool", JsonValueKind.False or JsonValueKind.True) => json,
            ("int", JsonValueKind.Number) when int.TryParse(json, out _) => json,
            ("long", JsonValueKind.Number) when long.TryParse(json, out _) => json + "L",
            ("float", JsonValueKind.Number) => json + "F",
            ("double", JsonValueKind.Number) => json + "D",
            ("decimal", JsonValueKind.Number) => json + "M",
            _ => throw new ContractError(110, $"Unsupported default for '{wire}'.")
        };
    }
}
