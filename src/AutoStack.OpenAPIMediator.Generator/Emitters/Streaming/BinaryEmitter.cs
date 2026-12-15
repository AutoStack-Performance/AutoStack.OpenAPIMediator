namespace AutoStack.OpenAPIMediator.Generator.Emitters.Streaming;

// The request stream belongs to the host. The response stream transfers to Results.Stream.
internal static class BinaryEmitter
{
    internal const string Type = "global::System.IO.Stream";

    internal static bool Matches(string media, IOpenApiSchema? schema) =>
        schema is { Format: "binary" } && Kind(schema) == JsonSchemaType.String && !RequestBody.RequestBodyEmitter.IsJson(media) ||
        media.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase) &&
            (schema == null || schema.Type == null);

    internal static string Read(IDictionary<string, IOpenApiMediaType> content, bool required)
    {
        var checks = new List<string>();
        foreach (var pair in content)
        {
            var schema = pair.Value.Schema;
            if (schema?.MinLength == null && schema?.MaxLength == null) continue;
            long min = schema.MinLength ?? 0;
            long max = schema.MaxLength ?? long.MaxValue;
            if (min > max) throw new ContractError(206, "Binary length limits conflict.");
            // Known lengths need no buffering. For chunked uploads, inspect at most
            // max+1 bytes (or just the minimum prefix) and rewind for the handler.
            long probe = max == long.MaxValue ? min : max + 1;
            checks.Add($$"""
                if (string.Equals(requestMedia, {{Quote(pair.Key)}}, StringComparison.OrdinalIgnoreCase))
                {
                    long length = http.Request.ContentLength ?? 0;
                    if (http.Request.ContentLength == null && hasBody)
                    {
                        http.Request.EnableBuffering();
                        var buffer = new byte[8192];
                        while (length < {{probe}}L)
                        {
                            int count = await http.Request.Body.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, {{probe}}L - length)), ct);
                            if (count == 0) break;
                            length += count;
                        }
                        http.Request.Body.Position = 0;
                    }
                    if (length < {{min}}L || length > {{max}}L) return global::Microsoft.AspNetCore.Http.Results.BadRequest();
                }
                """);
        }
        var allowed = string.Join(" || ", content.Keys.Select(key =>
            $"string.Equals(requestMedia, {Quote(key)}, StringComparison.OrdinalIgnoreCase)"));
        return $$"""
            var requestMedia = http.Request.ContentType?.Split(';')[0].Trim();
            var hasBody = http.Features.Get<global::Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>()?.CanHaveBody
                ?? http.Request.ContentLength > 0;
            if ((hasBody || requestMedia != null) && !({{allowed}}))
                return global::Microsoft.AspNetCore.Http.Results.StatusCode(415);
            {{(required ? "if (!hasBody && requestMedia == null) return global::Microsoft.AspNetCore.Http.Results.BadRequest();" : "")}}
            {{string.Join("\n", checks)}}
            var boundInput = {{(required ? "http.Request.Body" : "hasBody || requestMedia != null ? http.Request.Body : null")}};
            """;
    }

    internal static string Write(string body, string media, string status) => $$"""
        http.Response.StatusCode = {{status}};
        return global::Microsoft.AspNetCore.Http.Results.Stream({{body}}, {{Quote(media)}},
            enableRangeProcessing: {{(status == "200" ? "http.Request.Method == \"GET\" && " + body + ".CanSeek" : "false")}});
        """;
}
