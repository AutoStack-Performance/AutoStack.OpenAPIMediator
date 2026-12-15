using System.Net.Http.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("application/jsonl", "")]
    [InlineData("application/json-seq", "\u001e")]
    public async Task Exchange_duplex(string media, string marker)
    {
        using var response = await Exchange("POST", "relay", 200, accept: media,
            content: new StringContent(Row + Row, System.Text.Encoding.UTF8, "application/x-ndjson"));
        Assert.Equal(media, response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(marker + Row + marker + Row, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Invalid_initial_duplex_record_returns_400_and_late_error_aborts()
    {
        await Send("POST", "/api/exchange/relay", 400, "{}", media: "application/x-ndjson");
        await Exchange("POST", "relay", 406, accept: "text/plain",
            content: new StringContent(Row, System.Text.Encoding.UTF8, "application/x-ndjson"));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/exchange/relay");
        request.Headers.Add("X-Store-Role", "reader");
        request.Content = new StringContent(Row + "{}\n", System.Text.Encoding.UTF8, "application/x-ndjson");
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => client.SendAsync(request));
    }

    private const string Row = "{\"id\":1,\"title\":\"abc\"}\n";

    [Theory]
    [InlineData("application/jsonl")]
    [InlineData("application/x-ndjson")]
    [InlineData("application/json-seq")]
    [InlineData("application/vnd.store+json-seq")]
    [InlineData("text/event-stream")]
    public async Task Exchange_Stream_upload_has_no_batch_count_limit(string media)
    {
        var events = media == "text/event-stream";
        var line = events ? "id: 11\ndata: hi\n\n" : media.EndsWith("json-seq") ? "\u001e" + Row : Row;
        var body = string.Concat(Enumerable.Repeat(line, 10001));
        using var response = await Send("POST", "/api/exchange/ingest" + (events ? "-events" : ""), 200, body, media: media);
        Assert.Equal(10001, await response.Content.ReadFromJsonAsync<long>());
    }

    [Fact]
    public async Task Exchange_Stream_upload_caps_each_record_instead_of_total_length()
    {
        var longRow = "{\"id\":1,\"title\":\"" + new string('a', 2200000) + "\"}\n";
        using var response = await Send("POST", "/api/exchange/ingest", 200, longRow + longRow, media: "application/jsonl");
        Assert.Equal(2, await response.Content.ReadFromJsonAsync<long>());
        await Send("POST", "/api/exchange/ingest", 413, new string(' ', 4194305), media: "application/jsonl");
    }

    [Theory]
    [InlineData("application/jsonl", Row + "{}", 400, 1)]
    [InlineData("application/x-ndjson", Row + "{", 400, 1)]
    [InlineData("application/json-seq", "\u001e" + Row + "\u001e{}", 400, 1)]
    [InlineData("application/jsonl", "null\n", 400, 1)]
    [InlineData("application/json", Row, 415, 0)]
    public async Task Exchange_Stream_upload_rejects_bad_framing_and_late_errors(string media, string body, int status, int count) =>
        await Send("POST", "/api/exchange/ingest", status, body, dispatched: count, media: media);
}
