using AutoStack.OpenAPIMediator.Generator.Emitters.Models;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;

// Split structural delimiters before decoding escaped query values. Keep the
// generated request model independent of ASP.NET and its collection types.
internal static class StyleEmitter
{
    internal static string? Reader(IOpenApiParameter parameter, Binding b, string? media)
    {
        var query = b.Source == ParameterLocation.Query;
        var header = b.Source == ParameterLocation.Header;
        var cookie = b.Source == ParameterLocation.Cookie;
        var style = parameter.Style ?? (query || cookie ? ParameterStyle.Form : ParameterStyle.Simple);
        var kind = Kind(b.Schema);
        var obj = kind == JsonSchemaType.Object;
        var array = kind == JsonSchemaType.Array;
        var explode = parameter.Explode;
        if (media == null)
        {
            var valid = style switch
            {
                ParameterStyle.Form => query || cookie,
                ParameterStyle.DeepObject => query && explode && obj,
                ParameterStyle.PipeDelimited or ParameterStyle.SpaceDelimited => query && !explode && (array || obj),
                ParameterStyle.Simple => header || b.Source == ParameterLocation.Path,
                ParameterStyle.Matrix or ParameterStyle.Label => b.Source == ParameterLocation.Path,
                _ => false
            };
            if (!valid || kind == 0 || array && (b.Schema.Items == null ||
                Kind(b.Schema.Items) is JsonSchemaType.Array or JsonSchemaType.Object))
                throw new ContractError(104, $"Unsupported parameter style for '{b.Wire}'.");
            if (!obj && style is ParameterStyle.Simple or ParameterStyle.Form &&
                (!array || query && explode || header && !explode)) return null;
        }
        var name = Quote(b.Wire);
        var variable = "bound" + b.Name;
        var type = b.Type.TrimEnd('?');
        var missing = b.Required ? "throw new JsonException();" : $"{variable} = {b.Default ?? "null"};";
        var code = new List<string>();
        var parse = new List<string>();
        const string values = "global::Microsoft.Extensions.Primitives.StringValues";
        var condition = "parts.Length != 0";
        if (media == null && obj && query && explode)
        {
            var fields = RecordEmitter.Properties(b.Schema, true).Select(p => Quote(p.Wire)).ToArray();
            code.Add($"var map = new Dictionary<string, {values}>(StringComparer.Ordinal);");
            if (style == ParameterStyle.DeepObject)
            {
                code.Add($$"""
                    foreach (var pair in http.Request.Query)
                    {
                        if (!pair.Key.StartsWith({{name}} + "[", StringComparison.Ordinal)) continue;
                        if (!pair.Key.EndsWith(']') || pair.Key.Length <= {{b.Wire.Length + 2}}) throw new JsonException();
                        map.Add(pair.Key[{{b.Wire.Length + 1}}..^1], pair.Value);
                    }
                    """);
            }
            else
            {
                if (fields.Length == 0) throw new ContractError(104, "Declare fields for an exploded query object.");
                foreach (var field in fields)
                    code.Add($"if (http.Request.Query.ContainsKey({field})) map.Add({field}, http.Request.Query[{field}]);");
            }
            condition = "map.Count > 0";
            parse.Add(style == ParameterStyle.DeepObject
                ? new DeepObjectEmitter().Read(b.Schema)
                : FormValueEmitter.Object(b.Schema, "map", "node"));
        }
        else
        {
            bool rawQuery = query && media == null && style == ParameterStyle.Form && (obj || array);
            if (rawQuery)
                code.Add($$"""
                    var parts = (http.Request.QueryString.Value ?? "").TrimStart('?').Split('&')
                        .Select(p => p.Split('=', 2)).Where(p => string.Equals(global::System.Net.WebUtility.UrlDecode(p[0]), {{name}}, StringComparison.OrdinalIgnoreCase))
                        .Select(p => p.Length == 2 ? p[1] : "").ToArray();
                    """);
            else if (query || header)
                code.Add($"var parts = http.Request.{(query ? "Query" : "Headers")}[{name}].Select(s => s ?? string.Empty).ToArray();");
            else if (cookie)
                code.Add($"var parts = cookieValues.TryGetValue({name}, out var raw) ? raw.Select(v => Uri.UnescapeDataString(v!)).ToArray() : Array.Empty<string>();");
            else
                code.Add($"var parts = http.Request.RouteValues[{name}] is string route ? new[] {{ route }} : Array.Empty<string>();");
            parse.Add(header && array && media == null ? "var value = string.Join(\",\", parts);" :
                "var value = parts.Length == 1 ? parts[0] : throw new JsonException();");
            if (media != null)
            {
                if (media == "text/plain" && kind == JsonSchemaType.String) parse.Add("var node = JsonValue.Create(value);");
                else if (media == "application/json" || media.EndsWith("+json", StringComparison.OrdinalIgnoreCase))
                    parse.Add("var node = JsonNode.Parse(value, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }) ?? throw new JsonException();");
                else throw new ContractError(104, $"Unsupported parameter content '{media}'.");
            }
            else
            {
                var prefix = style switch
                {
                    ParameterStyle.Label => ".",
                    ParameterStyle.Matrix when explode && obj => ";",
                    ParameterStyle.Matrix => ";" + b.Wire + "=",
                    _ => ""
                };
                if (prefix.Length > 0)
                    parse.Add($"if (!value.StartsWith({Quote(prefix)}, StringComparison.Ordinal)) throw new JsonException(); value = value[{prefix.Length}..];");
                if (style == ParameterStyle.Matrix && !array && !obj)
                    parse.Add("if (value.Contains(';')) throw new JsonException();");
                var delimiter = style switch
                {
                    ParameterStyle.Matrix when explode => obj ? ";" : prefix,
                    ParameterStyle.Label when explode => ".",
                    ParameterStyle.SpaceDelimited => " ",
                    ParameterStyle.PipeDelimited => "|",
                    _ => ","
                };
                string Decode(string s) => rawQuery ? $"global::System.Net.WebUtility.UrlDecode({s})" : s;
                if (array || obj)
                    parse.Add($"var tokens = value.Split({Quote(delimiter)}, StringSplitOptions.{(header ? "TrimEntries" : "None")});");
                if (array)
                {
                    if (style == ParameterStyle.Matrix && explode) parse.Add("if (tokens.Any(t => t.Contains(';'))) throw new JsonException();");
                    parse.Add($"var node = new JsonArray(tokens.Select(t => {FormValueEmitter.Node(b.Schema.Items!, Decode("t"))}).ToArray());");
                }
                else if (obj)
                {
                    parse.Add($"var map = new Dictionary<string, {values}>(StringComparer.Ordinal);");
                    parse.Add(explode ? """
                        foreach (var token in tokens)
                        {
                            var pair = token.Split('=', 2);
                            if (pair.Length != 2 || pair[0].Length == 0 || !map.TryAdd(pair[0], pair[1])) throw new JsonException();
                        }
                        """ : $$"""
                        if (tokens.Length % 2 != 0) throw new JsonException();
                        for (int i = 0; i < tokens.Length; i += 2)
                            if (tokens[i].Length == 0 || !map.TryAdd({{Decode("tokens[i]")}}, {{Decode("tokens[i+1]")}})) throw new JsonException();
                        """);
                    parse.Add(FormValueEmitter.Object(b.Schema, "map", "node"));
                }
                else parse.Add($"var node = {FormValueEmitter.Node(b.Schema, "value")};");
            }
        }
        return $$"""
            {{b.Type}} {{variable}};
            try
            {
                {{string.Join("\n", code)}}
                if ({{condition}})
                {
                    {{string.Join("\n", parse)}}
                    {{variable}} = node!.Deserialize<{{type}}>(WireJson.Info<{{type}}>())!;
                }
                else { {{missing}} }
            }
            catch (JsonException) { return global::Microsoft.AspNetCore.Http.Results.BadRequest(); }
            """;
    }
}
