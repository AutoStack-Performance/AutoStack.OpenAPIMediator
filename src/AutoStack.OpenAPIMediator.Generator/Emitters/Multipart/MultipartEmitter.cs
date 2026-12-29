using AutoStack.OpenAPIMediator.Generator.Emitters.Models;
using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Emitters.RequestBody;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Multipart;

internal sealed class MultipartEmitter
{
    private readonly List<string> methods = [];
    private int next;

    internal string Read(IOpenApiMediaType content, IOpenApiSchema schema, PositionalParts? tuple)
    {
        var method = Reader(schema, content.Encoding, content.PrefixEncoding, content.ItemEncoding, tuple);
        return $$"""
            int totalParts = 0;
            {{string.Join("\n", methods)}}
            var decoded = await {{method}}(http.Request.Body, http.Request.ContentType!);
            """;
    }

    private string Reader(IOpenApiSchema schema, IDictionary<string, OpenApiEncoding>? named,
        IList<OpenApiEncoding>? prefix, OpenApiEncoding? rest, PositionalParts? tuple = null)
    {
        if (next > 64) throw new ContractError(105, "Multipart encoding nesting is too deep.");
        if (Kind(schema) is not (JsonSchemaType.Object or JsonSchemaType.Array) && tuple == null) throw new ContractError(105, "Multipart requires an object or array.");
        var name = "ReadParts" + next++;
        var body = new List<string>();
        bool array = Kind(schema) == JsonSchemaType.Array;
        string setup = "";
        if (tuple != null)
        {
            if (named != null) throw new ContractError(105, "Named encoding conflicts with positional multipart.");
            setup = "int position = 0;";
            if (tuple.Rest != null) setup += "var remaining = new JsonArray(); output[\"remaining\"] = remaining;";
            if (tuple.Maximum != null) body.Add($"if (position >= {tuple.Maximum}) throw new JsonException();");
            body.Add("switch (position++) {");
            var count = Math.Max(tuple.Prefix.Length, tuple.Rest == null ? 0 : prefix?.Count ?? 0);
            for (var i = 0; i < count; i++)
            {
                var field = i < tuple.Prefix.Length ? tuple.Prefix[i] : tuple.Rest!;
                var assign = i < tuple.Prefix.Length ? $"output[\"part{i + 1}\"] = DATA;" : "remaining.Add((JsonNode?)DATA);";
                var spec = i < prefix?.Count ? prefix[i] : rest;
                body.Add($"case {i}: {{ {Part(field, spec, assign)} break; }}");
            }
            body.Add(tuple.Rest == null ? "default: throw new JsonException(); }" :
                $"default: {{ {Part(tuple.Rest, rest, "remaining.Add((JsonNode?)DATA);")} break; }} }}");
        }
        else if (array)
        {
            if (named?.Count > 0 || schema.Items == null)
                throw new ContractError(105, "Positional multipart requires an item type.");
            body.Add("switch (output.Count) {");
            for (int i = 0; i < (prefix?.Count ?? 0); i++)
                body.Add($"case {i}: {{ {Part(schema.Items, prefix![i], "output.Add((JsonNode?)DATA);")} break; }}");
            body.Add($"default: {{ {Part(schema.Items, rest, "output.Add((JsonNode?)DATA);")} break; }} }}");
        }
        else
        {
            if (prefix != null || rest != null || Kind(schema) != JsonSchemaType.Object)
                throw new ContractError(105, "Named multipart requires an object schema.");
            body.Add("""
                if (!global::Microsoft.Net.Http.Headers.ContentDispositionHeaderValue.TryParse(part.ContentDisposition, out var disposition) ||
                    !disposition.DispositionType.Equals("form-data", StringComparison.OrdinalIgnoreCase)) throw new JsonException();
                var field = global::Microsoft.Net.Http.Headers.HeaderUtilities.RemoveQuotes(disposition.Name).Value;
                switch (field) {
                """);
            foreach (var (wire, property, _) in RecordEmitter.Properties(schema, true))
            {
                var encoding = named?.TryGetValue(wire, out var enc) == true ? enc : null;
                var repeated = Kind(property) == JsonSchemaType.Array &&
                    encoding?.ContentType?.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) != true &&
                    encoding?.ContentType != "application/json";
                var assign = repeated
                    ? "(output[field] ??= new JsonArray()).AsArray().Add((JsonNode?)DATA);"
                    : "if (output.ContainsKey(field)) throw new JsonException(); output[field] = DATA;";
                body.Add($"case {Quote(wire)}: {{ {Part(repeated ? property.Items! : property, encoding, assign)} break; }}");
            }
            body.Add(schema.AdditionalPropertiesAllowed ? "default: break; }" : "default: throw new JsonException(); }");
        }
        methods.Add($$"""
            async Task<JsonNode> {{name}}(global::System.IO.Stream stream, string contentType)
            {
                var info = global::Microsoft.Net.Http.Headers.MediaTypeHeaderValue.Parse(contentType);
                var boundary = global::Microsoft.Net.Http.Headers.HeaderUtilities.RemoveQuotes(info.Boundary).Value;
                if (string.IsNullOrWhiteSpace(boundary) || boundary.Length > 70) throw new JsonException();
                var reader = new global::Microsoft.AspNetCore.WebUtilities.MultipartReader(boundary, stream)
                    { BodyLengthLimit = 4194304 };
                var output = new {{(array ? "JsonArray" : "JsonObject")}}();
                {{setup}}
                while (await reader.ReadNextSectionAsync(ct) is { } part)
                {
                    if (++totalParts > 128) throw new JsonException();
                    string media = part.ContentType?.Split(';')[0].Trim() ?? "text/plain";
                    {{string.Join("\n", body)}}
                }
                return output;
            }
            """);
        return name;
    }

    private string Part(IOpenApiSchema schema, OpenApiEncoding? encoding, string assign)
    {
        string media = encoding?.ContentType ?? (Kind(schema) == JsonSchemaType.Object ? "application/json" : "text/plain");
        var code = new List<string> { $"if (!media.Equals({Quote(media)}, StringComparison.OrdinalIgnoreCase)) throw new JsonException();" };
        foreach (var header in encoding?.Headers?.Where(h => h.Value.Required) ?? [])
            code.Add($"if (part.Headers == null || !part.Headers.ContainsKey({Quote(header.Key)})) throw new JsonException();");
        string value;
        if (media.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
        {
            var read = Reader(schema, encoding?.Encoding, encoding?.PrefixEncoding, encoding?.ItemEncoding);
            value = $"await {read}(part.Body, part.ContentType!)";
        }
        else if (RequestBodyEmitter.IsJson(media))
            value = "(await JsonNode.ParseAsync(part.Body, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }, cancellationToken: ct) ?? throw new JsonException())";
        else if (schema.Format == "byte")
        {
            code.Add("using var bytes = new global::System.IO.MemoryStream(); await part.Body.CopyToAsync(bytes, ct);");
            value = "JsonValue.Create(Convert.ToBase64String(bytes.ToArray()))";
        }
        else
        {
            code.Add("using var text = new global::System.IO.StreamReader(part.Body, new global::System.Text.UTF8Encoding(false, true), leaveOpen: true);");
            value = FormValueEmitter.Node(schema, "await text.ReadToEndAsync(ct)");
        }
        code.Add(assign.Replace("DATA", value));
        return string.Join("\n", code);
    }
}
