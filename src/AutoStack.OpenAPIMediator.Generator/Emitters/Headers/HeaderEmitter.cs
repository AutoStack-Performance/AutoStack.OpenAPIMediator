using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Headers;

internal sealed record Header(string Wire, string Member, string Type, bool Required, IOpenApiSchema Schema, bool Json, bool Explode);

internal static class HeaderEmitter
{
    internal static List<Header> Read(ModelPipeline models, IOpenApiResponse response, string caseName, string? operationId)
    {
        var headers = new List<Header>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Body" };
        if (response.Headers != null)
        {
            foreach (var h in response.Headers.OrderBy(h => h.Key, StringComparer.Ordinal))
            {
                if (models.Run.Conventions.MiddlewareHeader(h.Key, operationId, true)) continue;
                var member = Pascal(h.Key);
                var json = h.Value.Content?.Count == 1 && h.Value.Content.ContainsKey("application/json");
                var schema = json ? h.Value.Content!["application/json"].Schema : h.Value.Schema;
                if (h.Key.Length == 0 || h.Key.Any(c => c > 127 || !(char.IsLetterOrDigit(c) || "!#$%&'*+-.^_`|~".Contains(c))) ||
                    !used.Add(member) || h.Key.ToLowerInvariant() is "content-length" or "transfer-encoding" or "content-type"
                    or "connection" or "trailer" or "upgrade" or "keep-alive" ||
                    schema == null || json && h.Value.Schema != null || !json && (h.Value.Content?.Count > 0 ||
                    Kind(schema) == 0 || schema.Items is { } item && Kind(item) is JsonSchemaType.Array or JsonSchemaType.Object ||
                    schema.Properties?.Values.Any(p => Kind(p) is JsonSchemaType.Array or JsonSchemaType.Object) == true))
                    throw new ContractError(106, $"Invalid or reserved response header '{h.Key}'.");
                string ht = models.TypeOf(schema, caseName + member, false);
                headers.Add(new(h.Key, member, h.Value.Required ? ht : models.Run.Json.Track(Optional(ht)),
                    h.Value.Required, schema, json, h.Value.Explode));
            }
        }
        return headers;
    }

    internal static IEnumerable<string> Write(IReadOnlyList<Header> headers, string variable)
    {
        foreach (var h in headers)
        {
            string member = variable + "." + h.Member;
            string local = "header" + h.Member;
            var error = $"throw new InvalidOperationException({Quote("Invalid " + h.Wire)});";
            bool array = Kind(h.Schema) == JsonSchemaType.Array;
            bool obj = Kind(h.Schema) == JsonSchemaType.Object;
            if ((array || obj) && h.Required) yield return $"if ({member} is null) {error}";
            var separator = Quote(h.Explode ? "=" : ",");
            if (obj && !h.Json)
            {
                yield return $$"""
                    static string {{local}}Pair(JsonProperty entry)
                    {
                        var value = entry.Value.ValueKind switch
                        {
                            JsonValueKind.String => entry.Value.GetString()!,
                            JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => entry.Value.GetRawText(),
                            _ => throw new InvalidOperationException("Expected a scalar header property.")
                        };
                        if (entry.Name.IndexOfAny([',','=']) >= 0 || value.Contains(',')) {{error}}
                        return entry.Name + {{separator}} + value;
                    }
                    """;
            }
            var format = h.Json ? $"WireJson.Element({member}).GetRawText()" :
                obj ? $"string.Join(\",\", WireJson.Element({member}).EnumerateObject().Where(e => e.Value.ValueKind != JsonValueKind.Null).Select({local}Pair))" : array
                ? $"string.Join(\",\", {member}.Select(v => {Format(h.Schema.Items!, "v")}))"
                : Format(h.Schema, member);
            if (!h.Required) format = $"{member} is null ? null : {format}";
            yield return $"var {local} = {format};";
            string guard = h.Required ? "" : $"{local} != null && ";
            var invalid = $"string.IsNullOrWhiteSpace({local}) || {local}.AsSpan().ContainsAnyExceptInRange(' ', '~')";
            if (h.Wire.Equals("ETag", StringComparison.OrdinalIgnoreCase))
                invalid += $" || {local} == \"*\" || !global::Microsoft.Net.Http.Headers.EntityTagHeaderValue.TryParse({local}, out _)";
            if (h.Wire.Equals("Location", StringComparison.OrdinalIgnoreCase))
                invalid += $" || !Uri.IsWellFormedUriString({local}, UriKind.RelativeOrAbsolute)";
            yield return $"if ({guard}({invalid})) {error}";
        }

        // Do not write any headers until every value has been checked.
        foreach (var h in headers)
        {
            var guard = h.Required ? "" : $"if (header{h.Member} != null) ";
            yield return $"{guard}http.Response.Headers[{Quote(h.Wire)}] = header{h.Member};";
        }
    }

    private static string Format(IOpenApiSchema schema, string value)
    {
        if (schema.Enum?.Count > 0 || Kind(schema) == JsonSchemaType.Boolean ||
            schema.Format is "date" or "time" or "date-time" or "byte" or "uri" or "uri-reference")
            return $"WireJson.Element({value}).ToString()" +
                (Kind(schema) == JsonSchemaType.Boolean ? ".ToLowerInvariant()" : "");
        return $"Convert.ToString({value}, CultureInfo.InvariantCulture)";
    }
}
