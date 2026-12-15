namespace AutoStack.OpenAPIMediator.Generator.Emitters.Streaming;

// Parse one record at a time. Hold only the typed items until batch validation
// succeeds so an invalid final record cannot trigger a partial dispatch.
internal static class SequenceReaderEmitter
{
    internal static string Read(bool events, string type)
    {
        string array = type.TrimEnd('?');
        string element = array.Substring(0, array.Length - 2);
        return $$"""
            var decoded = new List<{{element}}>();
            using var reader = new global::System.IO.StreamReader(http.Request.Body,
                new global::System.Text.UTF8Encoding(false, true), false, leaveOpen: true);
            var buffer = new char[8192];
            var row = new global::System.Text.StringBuilder();
            int total = 0;
            int read;
            void AddRecord(string json)
            {
                if (decoded.Count == 10000) throw new JsonException();
                decoded.Add(JsonSerializer.Deserialize<{{element}}>(json, WireJson.Info<{{element}}>())!);
            }
            {{(events ? Events : Json)}}
            while ((read = await reader.ReadAsync(buffer.AsMemory(), ct)) != 0)
            {
                total += read;
                if (total > 4 * 1024 * 1024) throw new JsonException();
                for (var pos = 0; pos < read; pos++) Consume(buffer[pos]);
            }
            {{(events ? "" : "if (sequence) FinishSequence(); else if (row.Length != 0) AddRecord(row.ToString());")}}
            """;
    }

    internal static string Stream(bool events, string element, ICollection<string> media, string validation, bool sharedCompletion)
    {
        var allowed = string.Join(" || ", media.Select(key =>
            $"string.Equals(requestMedia, {Quote(key)}, StringComparison.OrdinalIgnoreCase)"));
        var finish = events ? "" : "if (sequence) FinishSequence(); else if (row.Length != 0) AddRecord(row.ToString());";
        return $$"""
            var requestMedia = http.Request.ContentType?.Split(';')[0].Trim();
            if (!({{allowed}})) return global::Microsoft.AspNetCore.Http.Results.StatusCode(415);
            if (!(http.Features.Get<global::Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>()?.CanHaveBody ?? http.Request.ContentLength > 0))
                return global::Microsoft.AspNetCore.Http.Results.BadRequest();
            int startedUpload = 0;
            {{(sharedCompletion ? "" : "bool finishedUpload = false;")}}
            async IAsyncEnumerable<{{element}}> ReadUpload([global::System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
            {
                if (Interlocked.Exchange(ref startedUpload, 1) != 0)
                    throw new InvalidOperationException("A request stream is single-use.");
                using var reader = new global::System.IO.StreamReader(http.Request.Body,
                    new global::System.Text.UTF8Encoding(false, true), false, leaveOpen: true);
                var buffer = new char[8192];
                var row = new global::System.Text.StringBuilder();
                int size = 0;
                {{element}} pending = default!;
                bool ready = false;
                void AddRecord(string json)
                {
                    var currentItem = JsonSerializer.Deserialize<{{element}}>(json, WireJson.Info<{{element}}>());
                    if ((object?)currentItem is null) throw new JsonException();
                    {{validation}}
                    pending = currentItem;
                    ready = true;
                    size = 0;
                }
                {{(events ? Events : Json)}}
                while (true)
                {
                    int count;
                    try { count = await reader.ReadAsync(buffer.AsMemory(), token); }
                    catch (global::System.Text.DecoderFallbackException) { throw new BadHttpRequestException("Invalid UTF-8."); }
                    if (count == 0) break;
                    for (int i = 0; i < count; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        if (++size > 4 * 1024 * 1024) throw new BadHttpRequestException("Record too large.", 413);
                        try { Consume(buffer[i]); }
                        catch (JsonException) { throw new BadHttpRequestException("Invalid upload record."); }
                        if (ready) { ready = false; yield return pending; }
                    }
                }
                try { {{finish}} }
                catch (JsonException) { throw new BadHttpRequestException("Invalid final record."); }
                if (ready) yield return pending;
                finishedUpload = true;
            }
            var boundInput = ReadUpload(ct);
            """;
    }

    private const string Json = """
        bool sequence = requestMedia!.EndsWith("json-seq", StringComparison.OrdinalIgnoreCase);
        bool started = false;
        void FinishSequence()
        {
            if (!started) return;
            if (row.Length == 0 || row[row.Length - 1] != '\n') throw new JsonException();
            AddRecord(row.ToString());
            row.Clear();
        }
        void Consume(char current)
        {
            if (sequence)
            {
                if (current == '\u001e')
                {
                    FinishSequence();
                    started = true;
                }
                else if (!started) throw new JsonException();
                else row.Append(current);
            }
            else if (current == '\n')
            {
                AddRecord(row.ToString());
                row.Clear();
            }
            else row.Append(current);
        }
        """;

    private const string Events = """
        var fields = new JsonObject();
        var data = new global::System.Text.StringBuilder();
        bool first = true, cr = false;
        void Consume(char current)
        {
            if (first)
            {
                first = false;
                if (current == '\ufeff') return;
            }
            bool skip = cr && current == '\n';
            cr = current == '\r';
            if (skip) return;
            if (!cr && current != '\n')
            {
                row.Append(current);
                return;
            }
            var line = row.ToString();
            row.Clear();
            if (line.Length == 0)
            {
                if (data.Length > 0)
                {
                    fields["data"] = data.ToString(0, data.Length - 1);
                    AddRecord(fields.ToJsonString());
                }
                fields = new JsonObject();
                data.Clear();
                return;
            }
            int colon = line.IndexOf(':');
            string key = colon < 0 ? line : line[..colon];
            string value = colon < 0 ? "" : line[(colon + 1)..];
            if (value.StartsWith(' ')) value = value[1..];
            switch (key)
            {
                case "data": data.Append(value).Append('\n'); break;
                case "event": fields[key] = value; break;
                case "id" when !value.Contains('\0'): fields[key] = value; break;
                case "retry" when value.All(char.IsAsciiDigit) && int.TryParse(value, out int retry):
                    fields[key] = retry; break;
            }
        }
        """;
}
