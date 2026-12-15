using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    private async Task<HttpResponseMessage> Exchange(string method, string path, int status, string? json = null,
        string? cookie = null, string? accept = null, string? role = "reader", HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), "/api/exchange/" + path);
        if (cookie != null) request.Headers.Add("Cookie", cookie);
        if (accept != null) request.Headers.Add("Accept", accept);
        if (role != null) request.Headers.Add("X-Store-Role", role);
        if (json != null) request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        if (content != null) request.Content = content;
        int before = Dispatches;
        var response = await client.SendAsync(request);
        Assert.True((int)response.StatusCode == status, $"{method} {path} expected {status}, got {response.StatusCode}");
        native?.ObserveResponse(response);
        Assert.Equal(before + (status < 300 ? 1 : 0), Dispatches);
        return response;
    }

    [Theory]
    [InlineData("QUERY", 200, "reader", """{"term":"pen","limit":20}""")]
    [InlineData("QUERY", 400, "reader", null)]
    [InlineData("QUERY", 400, "reader", """{"term":"x"}""")]
    [InlineData("QUERY", 400, "reader", """{"term":"pen","limit":21}""")]
    [InlineData("QUERY", 401, null, null)]
    [InlineData("REPORT", 200, "reader", null)]
    [InlineData("PURGE", 204, "writer", null)]
    [InlineData("PURGE", 403, "reader", null)]
    [InlineData("PURGE", 401, null, null)]
    [InlineData("POST", 405, "writer", null)]
    public async Task Exchange_methods(string verb, int status, string? role, string? body)
    {
        var result = await Exchange(verb, "catalog", status, body, role: role);
        if (status == 204) Assert.Empty(await result.Content.ReadAsByteArrayAsync());
        if (status == 200 && verb == "QUERY")
            Assert.Equal("pen", (await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("term").GetString());
    }

    [Theory]
    [InlineData("term=red+pen&tags=a&tags=b&limit=1", 200)]
    [InlineData("term=red%20pen&tags=a&tags=b&limit=20", 200)]
    [InlineData("term=a", 400)]
    [InlineData("", 400)]
    [InlineData("term=pen&term=ink", 400)]
    [InlineData("term=pen&tags=a&tags=a", 400)]
    [InlineData("term=pen&tags=", 400)]
    [InlineData("term=pen&limit=0", 400)]
    [InlineData("term=pen&limit=null", 400)]
    [InlineData("term=pen&limit=x", 400)]
    [InlineData("term=pen&limit=2147483648", 400)]
    [InlineData("term=pen&unknown=x", 400)]
    public async Task Exchange_querystring(string query, int status)
    {
        var result = await Exchange("GET", "selection?" + query, status);
        if (status != 200) return;
        var filter = await result.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("red pen", filter.GetProperty("term").GetString());
        Assert.Equal("""["a","b"]""", filter.GetProperty("tags").GetRawText());
    }

    [Theory]
    [InlineData("store-theme=dark", "Dark:1")]
    [InlineData("store-theme=light; page=12", "Light:12")]
    [InlineData("page=2", null)]
    [InlineData("store-theme=dark; store-theme=light", null)]
    [InlineData("store-theme=dark; page=1; page=1", null)]
    [InlineData("store-theme=%64ark", null)]
    [InlineData("store-theme=unknown", null)]
    [InlineData("store-theme=light; page=0", null)]
    [InlineData("store-theme=dark; page=page", null)]
    [InlineData(null, null)]
    public async Task Exchange_cookie(string? cookie, string? expected)
    {
        var result = await Exchange("GET", "preferences", expected == null ? 400 : 200, cookie: cookie);
        if (expected != null) Assert.Equal(expected, await result.Content.ReadFromJsonAsync<string>());
    }

    [Theory]
    [InlineData("""{"kind":"sale","price":2}""", 200)]
    [InlineData("""{"text":"hello"}""", 200)]
    [InlineData("""{"text":"hello","kind":"future"}""", 200)]
    [InlineData("""{"kind":"sale","price":-1}""", 400)]
    [InlineData("""{"kind":"sale","text":"hello"}""", 400)]
    [InlineData("""{"kind":"other","price":1}""", 400)]
    [InlineData("""{"kind":"other","text":""}""", 400)]
    [InlineData("""{"kind":null,"text":"hello"}""", 400)]
    [InlineData("""{"kind":"other","kind":"other","text":"hello"}""", 400)]
    [InlineData("""{"Kind":"other","text":"hello"}""", 400)]
    [InlineData("{}", 400)]
    public async Task Exchange_default_mapping(string body, int status)
    {
        var result = await Exchange("POST", "notices", status, body);
        if (status == 200)
            Assert.True(JsonElement.DeepEquals(JsonDocument.Parse(body).RootElement, await result.Content.ReadFromJsonAsync<JsonElement>()));
    }

    [Theory]
    [InlineData("application/jsonl", "application/jsonl")]
    [InlineData("application/x-ndjson", "application/x-ndjson")]
    [InlineData("application/json-seq", "application/json-seq")]
    [InlineData("application/vnd.store+json-seq", "application/vnd.store+json-seq")]
    [InlineData("application/jsonl;q=0.1, application/json-seq;q=0.8", "application/json-seq")]
    [InlineData("application/jsonl;q=0, */*", "application/x-ndjson")]
    [InlineData("application/*;q=0.1, text/*;q=0.9", "application/jsonl")]
    [InlineData("application/jsonl;q=0, application/*;q=0, */*;q=1", null)]
    [InlineData("application/json-seq;q=0.7, application/jsonl;q=0.7", "application/jsonl")]
    [InlineData("text/plain", null)]
    [InlineData("*/*;q=0", null)]
    public async Task Exchange_sequences(string accept, string? media)
    {
        var result = await Exchange("GET", "lines", media == null ? 406 : 200, accept: accept);
        if (media == null) return;
        Assert.Equal(media, result.Content.Headers.ContentType!.MediaType);
        var lines = (await result.Content.ReadAsStringAsync()).Split('\n');
        Assert.Equal(3, lines.Length);
        Assert.Empty(lines[2]);
        for (int i = 0; i < 2; i++)
        {
            var sequence = media.EndsWith("json-seq", StringComparison.Ordinal);
            Assert.Equal(sequence, lines[i].StartsWith('\u001e'));
            using var item = JsonDocument.Parse(sequence ? lines[i][1..] : lines[i]);
            Assert.Equal($"Line\n{i + 1}", item.RootElement.GetProperty("title").GetString());
        }
    }

    [Theory]
    [InlineData(0, 200)]
    [InlineData(1, 200)]
    [InlineData(5, 200)]
    [InlineData(6, 400)]
    public async Task Exchange_events(int count, int status)
    {
        var result = await Exchange("GET", "events?count=" + count, status);
        if (status == 400) return;
        Assert.Equal("text/event-stream", result.Content.Headers.ContentType!.MediaType);
        var expected = string.Concat(Enumerable.Range(1, count).Select(i =>
            $"id: {i}\nevent: catalog\nretry: 500\ndata: item {i}\ndata: in stock\n\n"));
        Assert.Equal(expected, await result.Content.ReadAsStringAsync());
    }
}
