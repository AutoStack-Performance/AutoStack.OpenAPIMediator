using System.Text.Json.Nodes;
using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Responses;

internal static class ResponseInference
{
    // Status-specific Problem Details are handler outcomes. A shared, unconstrained
    // problem schema alone must never turn every middleware failure into a case.
    internal static string? Outcomes(OpenApiOperation operation, bool nullableSuccess, bool noContent)
    {
        var codes = new List<string>();
        foreach (var pair in operation.Responses!)
        {
            if (pair.Key.Length != 3 || pair.Key[0] is not ('4' or '5') || !pair.Key.All(char.IsDigit)) continue;
            var content = pair.Value.Content;
            if (content?.TryGetValue("application/problem+json", out var problem) == true &&
                problem.Schema?.Required?.Contains("status") == true &&
                problem.Schema.Properties?.TryGetValue("status", out var status) == true &&
                status.Enum is { Count: 1 } && status.Enum[0] is JsonValue literal)
            {
                if (literal.ToJsonString() != pair.Key)
                    throw new ContractError(106, $"Problem status must match {pair.Key} on {operation.OperationId}.");
                codes.Add(pair.Key);
            }
            else if (pair.Key == "404" && (nullableSuccess || noContent && content is not { Count: > 0 }))
                codes.Add("404");
        }
        return codes.Count == 0 ? null : string.Join("+", codes);
    }

    internal static string? Location(OperationContext source, string prefix, string path,
        IOpenApiSchema? schema, int status, List<Binding> parameters)
    {
        var operation = source.Operation;
        if (operation.Extensions?.TryGetValue("x-location-template", out var extension) == true)
        {
            if (extension is not JsonNodeExtension { Node: JsonValue value } ||
                !value.TryGetValue<string>(out var template) || !template.StartsWith("/", StringComparison.Ordinal))
                throw new ContractError(106, $"Invalid x-location-template on {operation.OperationId}.");
            return prefix.TrimEnd('/') + template;
        }
        if (schema?.Required == null || schema.Properties == null) return null;
        if (status == 200)
        {
            var parent = ResourcePath.Parent(source, prefix, schema);
            return parent == null ? null : BindRoute(prefix, parent, parameters);
        }
        if (status is not (201 or 202)) return null;
        var candidates = schema.Required.Where(k => schema.Properties.ContainsKey(k) && k.EndsWith("Id", StringComparison.Ordinal)).ToArray();
        string? key = schema.Required.Contains("id") ? "id" :
            candidates.Length == 1 ? candidates[0] :
            candidates.Length == 0 && schema.Required.Contains("key") ? "key" : null;
        if (key == null || !schema.Properties.TryGetValue(key, out var member) || AllowsNull(member) ||
            member.Enum?.Count > 0) return null;
        var scalar = Kind(member) == 0 && member.AllOf?.Count == 1 ? member.AllOf[0] : member;
        if (Kind(scalar) is not (JsonSchemaType.String or JsonSchemaType.Integer)) return null;
        var collection = ResourcePath.Collection(source, prefix, schema, status) ?? path;
        var bound = BindRoute(prefix, collection, parameters);
        return bound == null ? null : bound + "/{" + key + "}";
    }

    private static string? BindRoute(string prefix, string path, List<Binding> parameters)
    {
        foreach (var parameter in parameters.Where(p => p.Source == ParameterLocation.Path))
        {
            if (!path.Contains("{" + parameter.Wire + "}")) continue;
            if (parameter.Type is not ("Guid" or "int" or "long") || parameter.Adapter) return null;
            path = path.Replace("{" + parameter.Wire + "}", "{route." + parameter.Wire + "}");
        }
        return prefix.TrimEnd('/') + path.TrimEnd('/');
    }
}
