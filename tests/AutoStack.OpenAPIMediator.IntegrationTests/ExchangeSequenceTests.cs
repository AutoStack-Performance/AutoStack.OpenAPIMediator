using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Text;
using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData(0, "*/*", 204)]
    [InlineData(1, "application/json", 200)]
    [InlineData(2, "application/x-ndjson", 200)]
    [InlineData(2, "application/json-seq", 200)]
    [InlineData(4, "*/*", 400)]
    public async Task Exchange_mixed_delivery(int mode, string accept, int status)
    {
        using var response = await Exchange("GET", $"delivery?mode={mode}", status, accept: accept);
        var text = await response.Content.ReadAsStringAsync();
        if (status != 200)
        {
            Assert.False(response.Headers.Contains("X-Version"));
            if (status == 204) Assert.Empty(text);
            return;
        }
        Assert.Equal(accept, response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(mode == 1 ? "7" : "8", Assert.Single(response.Headers.GetValues("X-Version")));
        var records = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(mode, records.Length);
        for (int i = 0; i < records.Length; i++)
        {
            Assert.Equal(accept == "application/json-seq", records[i].StartsWith('\u001e'));
            using var json = JsonDocument.Parse(records[i].TrimStart('\u001e'));
            Assert.Equal(i + 1, json.RootElement.GetProperty("id").GetInt32());
        }
    }

    [Fact]
    public async Task Exchange_distinct_sequence_models()
    {
        using var response = await Exchange("GET", "delivery?mode=3", 200, accept: "text/event-stream");
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("9", Assert.Single(response.Headers.GetValues("X-Version")));
        Assert.Contains("event: catalog\n", await response.Content.ReadAsStringAsync());
        using var events = new StringContent("id: 11\ndata: hello\n\n", Encoding.UTF8, "text/event-stream");
        using var count = await Exchange("POST", "ingest", 200, content: events);
        Assert.Equal(1, await count.Content.ReadFromJsonAsync<long>());
    }

    private sealed class CancelAfterEvent(CancellationTokenSource source) : MemoryStream
    {
        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            if (Length > 0) source.Cancel();
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Exchange_cancellation_stops_after_first_event()
    {
        using var source = new CancellationTokenSource();
        await using var scope = app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider, RequestAborted = source.Token };
        await using var body = new CancelAfterEvent(source);
        context.Response.Body = body;
        context.Request.Method = "GET";
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ByName("WatchCatalog").RequestDelegate!(context));
        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal("id: 1\nevent: catalog\nretry: 500\ndata: item 1\ndata: in stock\n\n", Encoding.UTF8.GetString(body.ToArray()));
    }

    private const string FirstEntry = """{"id":1,"title":"one"}""";
    private const string SecondEntry = """{"id":2,"title":"two"}""";

    [Theory]
    [InlineData("application/jsonl", FirstEntry + "\n" + SecondEntry)]
    [InlineData("application/x-ndjson", FirstEntry + "\r\n" + SecondEntry + "\r\n")]
    [InlineData("application/json-seq", "\u001e{\n\"id\":1,\n\"title\":\"one\"}\n\u001e" + SecondEntry + "\n")]
    [InlineData("application/vnd.store+json-seq", "\u001e" + FirstEntry + "\n\u001e" + SecondEntry + "\n")]
    public async Task Exchange_upload_command(string media, string payload)
    {
        using var result = await Exchange("POST", "entries", 200, content: new StringContent(payload, Encoding.UTF8, media));
        Assert.Equal("application/jsonl", result.Content.Headers.ContentType?.MediaType);
        Assert.Equal(FirstEntry + "\n" + SecondEntry + "\n", await result.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("application/jsonl", FirstEntry + "\nnull\n", 400)]
    [InlineData("application/jsonl", FirstEntry + "\n{}\n", 400)]
    [InlineData("application/jsonl", FirstEntry + "\n\n" + SecondEntry, 400)]
    [InlineData("application/x-ndjson", FirstEntry + "\n{", 400)]
    [InlineData("application/json-seq", FirstEntry + "\n", 400)]
    [InlineData("application/json-seq", "\u001e" + FirstEntry, 400)]
    [InlineData("application/json-seq", "\u001e" + FirstEntry + "\n\u001e{", 400)]
    [InlineData("application/json", FirstEntry, 415)]
    public async Task Exchange_reject_invalid_batch(string media, string payload, int status) =>
        await Exchange("POST", "entries", status, content: new StringContent(payload, Encoding.UTF8, media));

    [Theory]
    [InlineData("1\n10\n", 200)]
    [InlineData("1\n2\n3\n4", 200)]
    [InlineData("1\n2\n3\n4\n5", 400)]
    [InlineData("0\n2", 400)]
    [InlineData("2\n11", 400)]
    [InlineData("2\nnull", 400)]
    public async Task Exchange_array_and_item_constraints(string payload, int status) =>
        await Exchange("POST", "numbers", status, content: new StringContent(payload, Encoding.UTF8, "application/jsonl"));

    [Theory]
    [InlineData(": comment\r\nid: A\r\nevent: ready\r\nretry: 100\r\ndata: first\r\ndata:  second\r\n\r\ndata:\r\n\r\n", 200)]
    [InlineData("data: incomplete\n", 400)]
    [InlineData(": comment\n\n", 400)]
    [InlineData("data: a\n\ndata: b\n\ndata: c\n\ndata: d\n\n", 400)]
    public async Task Exchange_receive_events(string payload, int status)
    {
        using var result = await Exchange("POST", "event-batch", status, content: new StringContent(payload, Encoding.UTF8, "text/event-stream"));
        if (status != 200) return;
        var events = await result.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, events.GetArrayLength());
        Assert.Equal("first\n second", events[0].GetProperty("data").GetString());
        Assert.Equal("A", events[0].GetProperty("id").GetString());
        Assert.Equal("ready", events[0].GetProperty("event").GetString());
        Assert.Equal(100, events[0].GetProperty("retry").GetInt32());
        Assert.Equal("", events[1].GetProperty("data").GetString());
    }

    [Theory]
    [InlineData("application/jsonl")]
    [InlineData("application/json-seq")]
    [InlineData("application/x-ndjson")]
    public async Task Exchange_records_cross_buffer_boundaries(string media)
    {
        var title = new string('x', 8174) + "🌍" + new string('y', 8193);
        var row = "{\"id\":1,\"title\":\"" + title + "\"}";
        var marker = media == "application/json-seq" ? "\u001e" : "";
        var payload = marker + row + "\r\n" + marker + SecondEntry + "\n";
        using var result = await Exchange("POST", "entries", 200, content: new StringContent(payload, Encoding.UTF8, media));
        var lines = (await result.Content.ReadAsStringAsync()).Split('\n');
        Assert.Equal(title, JsonSerializer.Deserialize<JsonElement>(lines[0]).GetProperty("title").GetString());
        Assert.Equal(SecondEntry, lines[1]);
    }

    [Theory]
    [InlineData("\ufeffdata: value\r\r")]
    [InlineData("retry: invalid\nid: a\0b\n: ignore\nunknown: anything\ndata: value\n\n")]
    public async Task Exchange_event_line_endings_and_ignored_fields(string payload)
    {
        using var result = await Exchange("POST", "event-batch", 200, content: new StringContent(payload, Encoding.UTF8, "text/event-stream"));
        var events = await result.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("value", events[0].GetProperty("data").GetString());
        Assert.False(events[0].TryGetProperty("retry", out var retry) && retry.ValueKind != JsonValueKind.Null);
        Assert.False(events[0].TryGetProperty("id", out var id) && id.ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public async Task Exchange_invalid_utf8_and_record_limits()
    {
        using var invalid = new ByteArrayContent([0xff, 0xfe]);
        invalid.Headers.ContentType = new("application/jsonl");
        await Exchange("POST", "entries", 400, content: invalid);
        await Exchange("POST", "entries", 400, content: new StringContent(
            string.Concat(Enumerable.Repeat(FirstEntry + "\n", 10001)), Encoding.UTF8, "application/jsonl"));
        await Exchange("POST", "entries", 400, content: new StringContent(
            new string(' ', 4 * 1024 * 1024) + FirstEntry, Encoding.UTF8, "application/jsonl"));
    }
}
