using AutoStack.OpenAPIMediator.Generator.Emitters.Models;
using AutoStack.OpenAPIMediator.Generator.Emitters.QueryParameters;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;

// Complex form data is decoded into the generated record at the HTTP boundary.
// JSON codecs keep enums, numeric limits and presence semantics consistent with bodies.
internal static class FormValueEmitter
{
    internal static Binding Read(IOpenApiParameter parameter, ModelPipeline models, string name, string wire, string member)
    {
        bool cookie = parameter.In == ParameterLocation.Cookie;
        var schema = parameter.Schema;
        string? media = null;
        if (!cookie)
        {
            if (schema != null || parameter.Content?.Count != 1)
                throw new ContractError(104, "Describe querystring with exactly one content type.");
            var format = parameter.Content.Single();
            media = format.Key;
            schema = format.Value.Schema;
            if (schema == null || !(media == "application/json" ||
                media == "application/x-www-form-urlencoded" && Kind(schema) == JsonSchemaType.Object ||
                media is "application/jsonpath" or "text/plain" && Kind(schema) == JsonSchemaType.String))
                throw new ContractError(104, "Use JSON, a form object, JSONPath or plain text for querystring.");
        }
        if (schema == null) throw new ContractError(104, $"Missing schema for {wire}.");
        string type = models.TypeOf(schema, name + member, true);
        var literal = parameter.Required ? null : QueryParameterEmitter.Default(schema, type, wire);
        if (!parameter.Required && literal == null) type = Optional(type);
        return new(member, wire, type, schema, parameter.Required, "", literal, Source: parameter.In,
            RawCookie: parameter.Style == ParameterStyle.Cookie, Explode: parameter.Explode, QueryMedia: media,
            FormEncoding: parameter.Content?.Values.FirstOrDefault()?.Encoding);
    }

    internal static string Node(IOpenApiSchema value, string text) => Kind(value) switch
    {
        JsonSchemaType.String => $"global::System.Text.Json.Nodes.JsonValue.Create({text})",
        JsonSchemaType.Boolean or JsonSchemaType.Integer or JsonSchemaType.Number =>
            $"(global::System.Text.Json.Nodes.JsonNode.Parse({text}) ?? throw new JsonException())",
        _ => throw new ContractError(104, "A form value must be scalar or a scalar array.")
    };

    internal static string Object(IOpenApiSchema schema, string collection, string node,
        IDictionary<string, OpenApiEncoding>? encoding = null)
    {
        var lines = new List<string> { $"var {node} = new global::System.Text.Json.Nodes.JsonObject();" };
        var index = 0;
        foreach (var property in RecordEmitter.Properties(schema, true))
        {
            string key = Quote(property.Wire);
            string values = node + "Field" + index++;
            lines.Add($"if ({collection}.TryGetValue({key}, out var {values})) {{");
            var field = encoding?.TryGetValue(property.Wire, out var selected) == true ? selected : null;
            if (field?.ContentType is "application/json" || Kind(property.Schema) == JsonSchemaType.Object)
            {
                lines.Add($"if ({values}.Count != 1) throw new JsonException();");
                lines.Add($"{node}[{key}] = JsonNode.Parse({values}[0]!, documentOptions: new JsonDocumentOptions {{ AllowDuplicateProperties = false }});");
            }
            else if (Kind(property.Schema) == JsonSchemaType.Array && property.Schema.Items is { } element)
            {
                var valuesExpression = values;
                if (field?.Explode == false)
                {
                    var separator = field.Style switch
                    {
                        ParameterStyle.PipeDelimited => "|",
                        ParameterStyle.SpaceDelimited => " ",
                        _ => ","
                    };
                    lines.Add($"if ({values}.Count != 1) throw new JsonException();");
                    valuesExpression += $"[0]!.Split({Quote(separator)})";
                }
                lines.Add($"{node}[{key}] = new global::System.Text.Json.Nodes.JsonArray({valuesExpression}.Select(value => {Node(element, "value!")}).ToArray());");
            }
            else
            {
                lines.Add($"if ({values}.Count != 1) throw new JsonException();");
                lines.Add($"{node}[{key}] = {Node(property.Schema, values + "[0]!")};");
            }
            lines.Add("}");
        }
        if (!schema.AdditionalPropertiesAllowed)
            lines.Add($"if ({node}.Count != {collection}.Count) throw new JsonException();");
        return string.Join("\n", lines);
    }

    internal const string Cookies = """
        var cookieValues = new Dictionary<string, global::Microsoft.Extensions.Primitives.StringValues>(StringComparer.Ordinal);
        foreach (var cookieLine in http.Request.Headers.Cookie)
        foreach (var pair in (cookieLine ?? "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var split = pair.IndexOf('=');
            if (split < 1) return global::Microsoft.AspNetCore.Http.Results.BadRequest();
            var cookieName = pair[..split];
            var cookieValue = pair[(split + 1)..];
            cookieValues.TryGetValue(cookieName, out var previous);
            cookieValues[cookieName] = global::Microsoft.Extensions.Primitives.StringValues.Concat(previous, cookieValue);
        }
        """;

    private static (string Condition, string Parse) Cookie(Binding binding, string stem)
    {
        var schema = binding.Schema;
        string wire = Quote(binding.Wire);
        string values = stem + "Values";
        string condition = $"cookieValues.TryGetValue({wire}, out var {values})";
        string one = $"if ({values}.Count != 1) throw new JsonException();";
        string Decode(string value) => binding.RawCookie ? value : $"Uri.UnescapeDataString({value})";
        if (Kind(schema) == JsonSchemaType.Array && schema.Items is { } item)
        {
            string source = binding.Explode ? values : $"{values}[0]!.Split(',')";
            return (condition, (binding.Explode ? "" : one) +
                $"var {stem} = new JsonArray({source}.Select(s => {Node(item, Decode("s!"))}).ToArray());");
        }
        if (Kind(schema) == JsonSchemaType.Object)
        {
            var fields = RecordEmitter.Properties(schema, true).Select(p => Quote(p.Wire)).ToArray();
            string map = stem + "Map";
            var code = $"var {map} = new Dictionary<string, global::Microsoft.Extensions.Primitives.StringValues>(StringComparer.Ordinal);";
            if (binding.Explode)
            {
                if (fields.Length == 0) throw new ContractError(104, "Declare the fields of an exploded cookie object.");
                condition = string.Join(" || ", fields.Select(key => $"cookieValues.ContainsKey({key})"));
                foreach (var key in fields)
                    code += $"if (cookieValues.ContainsKey({key})) {map}.Add({key}, cookieValues[{key}]);";
            }
            else
                code += one + $$"""
                    var tokens = {{values}}[0]!.Split(',');
                    if ((tokens.Length % 2) != 0) throw new JsonException();
                    for (int i = 0; i < tokens.Length; i += 2)
                        if (!{{map}}.TryAdd({{Decode("tokens[i]")}}, {{Decode("tokens[i+1]")}})) throw new JsonException();
                    """;
            return (condition, code + Object(schema, map, stem));
        }
        return (condition, one + $"var {stem} = {Node(schema, Decode(values + "[0]!"))};");
    }

    internal static string Bind(Binding binding, string variable)
    {
        var type = binding.Type.TrimEnd('?');
        string missing = binding.Required ? "throw new JsonException();" : $"{variable} = {binding.Default ?? "null"};";
        var stem = variable + "Data";
        string condition;
        string parse;
        if (binding.Source == ParameterLocation.QueryString)
        {
            condition = "http.Request.QueryString.HasValue";
            const string raw = "Uri.UnescapeDataString(http.Request.QueryString.Value![1..])";
            parse = binding.QueryMedia switch
            {
                "application/json" => $"var {stem} = JsonNode.Parse({raw}, documentOptions: new JsonDocumentOptions {{ AllowDuplicateProperties = false }}) ?? throw new JsonException();",
                "application/jsonpath" or "text/plain" => $"var {stem} = JsonValue.Create({raw});",
                _ => Object(binding.Schema, "http.Request.Query", stem, binding.FormEncoding)
            };
        }
        else (condition, parse) = Cookie(binding, stem);
        return $$"""
            {{binding.Type}} {{variable}};
            try
            {
                if ({{condition}})
                {
                    {{parse}}
                    {{variable}} = {{stem}}!.Deserialize<{{type}}>(WireJson.Info<{{type}}>())!;
                }
                else { {{missing}} }
            }
            catch (JsonException) { return global::Microsoft.AspNetCore.Http.Results.BadRequest(); }
            """;
    }
}
