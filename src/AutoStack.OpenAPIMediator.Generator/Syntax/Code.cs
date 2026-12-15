using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace AutoStack.OpenAPIMediator.Generator.Syntax;

internal static class Code
{
    internal static string Quote(string text) => SymbolDisplay.FormatLiteral(text, true);
    internal static string Pascal(string value)
    {
        var builder = new StringBuilder();
        bool upper = true;
        foreach (var ch in value)
        {
            if (!char.IsLetterOrDigit(ch)) { upper = true; continue; }
            if (builder.Length == 0 && char.IsDigit(ch)) builder.Append('_');
            builder.Append(upper ? char.ToUpperInvariant(ch) : ch);
            upper = false;
        }
        return builder.Length > 0 ? builder.ToString() : throw new ContractError(5, $"Invalid identifier '{value}'.");
    }

    internal static JsonObject Options(object source, params string[] known)
    {
        var extensions = source switch
        {
            IOpenApiExtensible writable => writable.Extensions,
            IOpenApiReadOnlyExtensible readOnly => readOnly.Extensions,
            _ => null
        };
        if (extensions?.TryGetValue("x-openapi-mediator", out var extension) != true) return new();
        if (extension is not JsonNodeExtension { Node: JsonObject options })
            throw new ContractError(5, "x-openapi-mediator must be an object.");
        foreach (var key in options.Select(e => e.Key))
        {
            if (!known.Contains(key)) throw new ContractError(6, $"Unknown x-openapi-mediator option '{key}'.", key);
            var value = options[key];
            bool valid = key switch
            {
                "generate" => value is JsonValue flag && flag.TryGetValue<bool>(out _),
                "authorization" => value is JsonObject,
                _ => value is JsonValue text && text.TryGetValue<string>(out var str) &&
                    (!string.IsNullOrWhiteSpace(str) || key == "routePrefix")
            };
            if (!valid) throw new ContractError(5, $"Invalid value for '{key}'.", key);
        }
        return options;
    }

    internal static JsonSchemaType Kind(IOpenApiSchema schema) => (schema.Type ?? 0) & ~JsonSchemaType.Null;
    internal static bool AllowsNull(IOpenApiSchema schema) =>
        (schema.Type & JsonSchemaType.Null) == JsonSchemaType.Null;
    internal static string Optional(string type) => type.EndsWith("?", StringComparison.Ordinal) ? type : type + "?";

    internal static string Doc(string? text) => string.IsNullOrWhiteSpace(text) ? "" :
        "/// <summary>" + System.Security.SecurityElement.Escape(string.Join(" ", text!.Split('\r','\n','\u0085','\u2028','\u2029'))) + "</summary>\n";

    internal static Diagnostic Issue(int number, string message, Location location)
    {
        var severity = number is 113 or 209 ? DiagnosticSeverity.Info : DiagnosticSeverity.Error;
        var descriptor = new DiagnosticDescriptor("OAM" + number.ToString("000", CultureInfo.InvariantCulture),
            "OpenAPI contract", "{0}", "OpenApiMediator", severity, true);
        return Diagnostic.Create(descriptor, location, message);
    }
}
