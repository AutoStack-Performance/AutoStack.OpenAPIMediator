using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Responses;

internal static class CreatedLocation
{
    internal static string Build(string id, string template, List<Binding> parameters, IOpenApiSchema response, bool requireIdentifier, string resultVariable)
    {
        if (!template.StartsWith("/", StringComparison.Ordinal)) throw Invalid(id);
        var parts = new List<string>();
        var hasIdentifier = false;
        foreach (var segment in template.Substring(1).Split('/'))
        {
            if (segment is "" or "." or "..") throw Invalid(id);
            if (segment.All(c => IdentifierChar(c) || c is '-' or '.' or '~'))
            {
                parts.Add(Quote("/" + segment));
                continue;
            }
            if (segment[0] != '{' || segment[segment.Length - 1] != '}') throw Invalid(id);
            var key = segment.Substring(1, segment.Length - 2);
            string expression;
            if (key.StartsWith("route.", StringComparison.Ordinal))
            {
                var wire = key.Substring("route.".Length);
                var binding = parameters.FirstOrDefault(p => p.Source == ParameterLocation.Path && p.Wire == wire);
                if (binding == null || !binding.Required || binding.Adapter ||
                    binding.Type is not ("Guid" or "int" or "long")) throw Invalid(id);
                expression = "bound" + binding.Name;
            }
            else
            {
                if (hasIdentifier || key.Length == 0 || !key.All(IdentifierChar) ||
                    response.Required?.Contains(key) != true ||
                    response.Properties?.TryGetValue(key, out var member) != true || AllowsNull(member) ||
                    member.Enum?.Count > 0) throw Invalid(id);
                // Some OpenAPI emitters wrap a reference to attach a format annotation.
                var scalar = Kind(member) == 0 && member.AllOf?.Count == 1 ? member.AllOf[0] : member;
                if (Kind(scalar) is not (JsonSchemaType.Integer or JsonSchemaType.String) ||
                    scalar.Enum?.Count > 0 || AllowsNull(scalar)) throw Invalid(id);
                hasIdentifier = true;
                expression = resultVariable + "." + Pascal(key);
            }
            parts.Add(Quote("/"));
            parts.Add($"Uri.EscapeDataString(Convert.ToString({expression}, CultureInfo.InvariantCulture)!)");
        }
        if (requireIdentifier && !hasIdentifier) throw Invalid(id);
        return string.Join(" + ", parts);
    }

    private static bool IdentifierChar(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_';

    private static ContractError Invalid(string id) => new(106,
        $"Location on {id} requires a local path with UUID or integer route segments and at most one required scalar result identifier (mandatory for 201).");
}
