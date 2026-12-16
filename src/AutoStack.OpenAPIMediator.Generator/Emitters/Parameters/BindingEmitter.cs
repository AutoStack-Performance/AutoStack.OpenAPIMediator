using AutoStack.OpenAPIMediator.Generator.Emitters.QueryParameters;
using AutoStack.OpenAPIMediator.Generator.Emitters.RequestBody;
using System.Text.RegularExpressions;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;

internal sealed record Binding(string Name, string Wire, string Type, IOpenApiSchema Schema, bool Required,
    string Attribute, string? Default, string? Media = null, ParameterLocation? Source = null, string? Reader = null,
    bool RawCookie = false, bool Explode = false, string? QueryMedia = null,
    string[]? MediaChoices = null, IOpenApiSchema? AdditionalValidation = null,
    IDictionary<string, OpenApiEncoding>? FormEncoding = null, string? SchemaValidator = null, bool StreamUpload = false, string? FileFields = null, Dictionary<string, Binding>? Alternatives = null)
{
    internal bool Adapter => Source != null && (Schema.Enum?.Count > 0 || Schema.Items?.Enum?.Count > 0);
}

internal static class BindingEmitter
{
    internal static List<Binding> Read(OperationContext source, ModelPipeline models, string name, string route)
    {
        var bindings = new List<Binding>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var path = Regex.Matches(route, @"\{([^{}]+)\}").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
        var parameters = source.GetEffectiveParameters().ToList();
        if (parameters.Any(p => p.In == ParameterLocation.QueryString) &&
            parameters.Count(p => p.In is ParameterLocation.QueryString or ParameterLocation.Query) != 1)
            throw new ContractError(104, "A querystring parameter must be the only query parameter.");
        foreach (var p in parameters)
        {
            var wire = p.Name ?? throw new ContractError(104, "Missing parameter name.");
            if (p.In == ParameterLocation.Header && models.Run.Conventions.MiddlewareHeader(wire, source.Operation.OperationId, false)) continue;
            var member = Pascal(wire);
            if (!used.Add(member)) throw new ContractError(111, $"Conflicting parameter '{wire}'.");
            if ((models.Run.Is32 && p.In == ParameterLocation.QueryString) || (p.In == ParameterLocation.Cookie && !(p.Content?.Count > 0)))
            {
                bindings.Add(FormValueEmitter.Read(p, models, name, wire, member));
                continue;
            }
            if (p.Content?.Count > 0 && (p.Content.Count != 1 || p.Schema != null))
                throw new ContractError(104, $"Use one parameter content type or schema for '{wire}'.");
            var media = p.Content?.Keys.SingleOrDefault();
            var schema = (media == null ? p.Schema : p.Content![media].Schema) ?? throw new ContractError(104, $"Specify a schema for {wire}.");
            string location = p.In switch
            {
                ParameterLocation.Path when p.Required && path.Remove(wire) => "Route",
                ParameterLocation.Query => "Query",
                ParameterLocation.Header => "Header",
                ParameterLocation.Cookie => "Cookie",
                _ => throw new ContractError(104, $"Unsupported binding for '{wire}'.")
            };

            string type = models.TypeOf(schema, name + member, true);
            var literal = QueryParameterEmitter.Default(schema, type, wire);
            if (!p.Required && literal == null) type = Optional(type);
            var description = p.Description is { Length: > 0 } text
                ? $"[global::System.ComponentModel.Description({Quote(text)})] " : "";
            var binding = new Binding(member, wire, type, schema, p.Required,
                $"{description}[From{location}(Name = {Quote(wire)})]", p.Required ? null : literal, Source: p.In);
            bindings.Add(binding with { Reader = StyleEmitter.Reader(p, binding, media) });
        }
        if (path.Count > 0) throw new ContractError(104, $"Missing path parameter '{path[0]}'.");
        RequestBodyEmitter.Bind(source, models, name, used, bindings);
        return bindings.OrderBy(b => b.Default != null).ToList();
    }

    internal static (string Signature, string Setup) Handler(string type, List<Binding> parameters)
    {
        var signature = new List<string>();
        var setup = new List<string>();
        if (parameters.Any(p => p.Source == ParameterLocation.Cookie)) setup.Add(FormValueEmitter.Cookies);
        var args = new List<string>();
        for (int i = 0; i < parameters.Count; i++)
        {
            var p = parameters[i];
            var raw = "bound" + p.Name;
            if (p.SchemaValidator is { } helper)
            {
                signature.Add($"{p.Attribute} JsonElement{(p.Required ? "" : "?")} {raw},");
                var invalid = p.Required ? $"!{helper}.Accepts({raw})" : $"{raw}.HasValue && !{helper}.Accepts({raw}.Value)";
                setup.Add($"if ({invalid}) return EndpointRegistration.ValidationError(http, new Dictionary<string, string[]> {{ [\"input\"] = [\"Request violates JSON Schema.\"] }});");
                args.Add(p.Required ? $"{helper}.Project({raw})" : $"{raw}.HasValue ? {helper}.Project({raw}.Value) : null");
                continue;
            }
            if (p.Reader != null)
            {
                setup.Add(p.Reader);
                args.Add(p.Alternatives == null ? raw : "selectedInput");
                continue;
            }
            if (p.Source is ParameterLocation.QueryString or ParameterLocation.Cookie)
            {
                setup.Add(FormValueEmitter.Bind(p, raw));
                args.Add(raw);
                continue;
            }
            var array = Kind(p.Schema) == JsonSchemaType.Array;
            var rawType = p.Adapter ? (array ? "string[]" : "string") : p.Type;
            if (!p.Required) rawType = Optional(rawType);
            signature.Add($"{p.Attribute} {rawType} {raw},");
            var argument = raw;
            if (p.Adapter)
            {
                var enumSchema = array ? p.Schema.Items! : p.Schema;
                var enumType = p.Type.TrimEnd('?', '[', ']');
                var arms = enumSchema.Enum!.Where(v => v != null && !JsonNullSentinel.IsJsonNullSentinel(v)).Select(v =>
                {
                    bool numeric = Kind(enumSchema) is JsonSchemaType.Integer or JsonSchemaType.Number;
                    string value = numeric ? v!.ToJsonString() : v!.GetValue<string>();
                    if (numeric && enumType.StartsWith("global::", StringComparison.Ordinal))
                        return $"{Quote(value)} => ({enumType})({value}L),";
                    string member = Enums.EnumEmitter.Member(value, numeric);
                    return $"{Quote(value)} => {enumType}.{member},";
                });
                setup.Add($"{enumType} Parse{i}(string value) => value switch {{ {string.Join(" ", arms)} _ => throw new FormatException() }};");
                argument = array ? $"{raw}.Select(Parse{i}).ToArray()" : $"Parse{i}({raw})";
                if (!p.Required) argument = $"{raw} is null ? {p.Default ?? "null"} : {argument}";
            }
            else if (p.Default != null) argument += " ?? " + p.Default;
            if (array && !p.Required && p.Source == ParameterLocation.Query)
                argument = $"http.Request.Query.ContainsKey({Quote(p.Wire)}) ? {argument} : null";
            args.Add(argument);
        }
        var inputs = string.Join("\n", signature);
        var construct = $"new {type}({string.Join(", ", args)})";
        if (setup.Count == 0) return (inputs, $"var message = {construct};");
        return (inputs, $$"""
            {{string.Join("\n", setup)}}
            {{type}} message;
            try { message = {{construct}}; }
            catch (Exception ex) when (ex is FormatException or OverflowException or JsonException) { return global::Microsoft.AspNetCore.Http.Results.BadRequest(); }
            """);
    }
}
