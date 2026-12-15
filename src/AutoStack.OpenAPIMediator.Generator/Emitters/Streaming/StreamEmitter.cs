using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Streaming;

internal sealed record StreamEmitter(string Type, int Status, string[] Media)
{
    internal static bool IsSequence(string media) => media is "application/jsonl" or "application/x-ndjson"
        or "application/json-seq" or "text/event-stream" || media.EndsWith("+json-seq", StringComparison.OrdinalIgnoreCase);

    internal static StreamEmitter[] Bind(ModelPipeline models, IOpenApiResponse response, int status, string name)
    {
        var content = response.Content!.Where(p => IsSequence(p.Key)).ToArray();
        var groups = new Dictionary<string, List<string>>();
        foreach (var pair in content)
        {
            var schema = pair.Value.ItemSchema ?? pair.Value.Schema?.Items ??
                throw new ContractError(106, $"Supply an itemSchema for sequential content '{pair.Key}'.");
            var suffix = content.Length > 1 && schema is not OpenApiSchemaReference ? Pascal(pair.Key) : "";
            var type = models.TypeOf(schema, name + suffix + "Item", false);
            if (!groups.TryGetValue(type, out var formats)) groups.Add(type, formats = []);
            formats.Add(pair.Key);
        }
        return groups.Select(g => new StreamEmitter(g.Key, status, g.Value.ToArray())).ToArray();
    }

    internal string Negotiate(string reject = "") => $$"""
        string[] offered = [{{string.Join(", ", Media.Select(Quote))}}];
        var accepted = http.Request.GetTypedHeaders().Accept;
        string? selected = null;
        double quality = 0;
        foreach (var candidate in offered)
        {
            var parsed = global::Microsoft.Net.Http.Headers.MediaTypeHeaderValue.Parse(candidate);
            var match = accepted?.Where(a => parsed.IsSubsetOf(a))
                .OrderByDescending(a => a.MatchesAllTypes ? 0 : a.MatchesAllSubTypes ? 1 : 2)
                .ThenByDescending(a => a.Quality ?? 1).FirstOrDefault();
            double score = accepted is not { Count: > 0 } ? 1 : match is null ? 0 : match.Quality ?? 1;
            if (score > quality) { selected = candidate; quality = score; }
        }
        if (selected == null) { {{reject}} return global::Microsoft.AspNetCore.Http.Results.StatusCode(406); }
        """;

    internal string Write(string source = "result", string? status = null, bool checkUpload = false)
    {
        var json = $$"""
            if (selected.EndsWith("json-seq", StringComparison.OrdinalIgnoreCase))
                await http.Response.Body.WriteAsync(new byte[] { 0x1e }, ct);
            await JsonSerializer.SerializeAsync(http.Response.Body, item, WireJson.Info<{{Type}}>(), cancellationToken: ct);
            await http.Response.WriteAsync("\n", ct);
            """;
        var events = """
            var fields = WireJson.Element(item);
            var frame = new System.Text.StringBuilder();
            foreach (var key in new[] { "id", "event", "retry", "data" })
            {
                if (!fields.TryGetProperty(key, out var field) || field.ValueKind == JsonValueKind.Null) continue;
                var text = field.ToString();
                if (key == "data")
                {
                    foreach (var line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
                        frame.Append("data: ").Append(line).Append('\n');
                    continue;
                }
                if (text.IndexOfAny(['\r','\n','\0']) >= 0 || key == "retry" && !text.All(char.IsAsciiDigit))
                    throw new InvalidOperationException("Invalid SSE field.");
                frame.Append(key).Append(": ").Append(text).Append('\n');
            }
            await http.Response.WriteAsync(frame.Append('\n').ToString(), ct);
            """;
        var write = !Media.Contains("text/event-stream") ? json : Media.Length == 1 ? events :
            $"if (selected == \"text/event-stream\") {{ {events} }} else {{ {json} }}";
        return $$"""
            http.Response.StatusCode = {{status ?? Status.ToString(global::System.Globalization.CultureInfo.InvariantCulture)}};
            http.Response.ContentType = selected;
            await foreach (var item in {{source}}.WithCancellation(ct))
            {
                {{write}}
                await http.Response.Body.FlushAsync(ct);
            }
            {{(checkUpload ? "if (!finishedUpload) throw new InvalidOperationException(\"Consume the entire upload before completing the response.\");" : "")}}
            return global::Microsoft.AspNetCore.Http.Results.Empty;
            """;
    }
}
