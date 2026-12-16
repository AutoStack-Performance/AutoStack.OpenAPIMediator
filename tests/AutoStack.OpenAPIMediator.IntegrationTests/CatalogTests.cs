using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Fact]
    public async Task Bodyless_operation_rejects_content_before_dispatch()
    {
        using var response = await Send("GET", "/api/catalog/headers", 400, "{}", dispatched: 0);
    }

    [Theory]
    [InlineData("a/b?c", "3", 200)]
    [InlineData("", "1", 200)]
    [InlineData("valid", "0", 400)]
    [InlineData("valid", "bad", 400)]
    public async Task Content_and_cookie_bindings(string terms, string value, int status)
    {
        var point = Uri.EscapeDataString("{\"x\":" + value + "}");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/catalog/mixed?terms={terms}&point={point}");
        request.Headers.Add("Cookie", "region=north%20west");
        request.Headers.Add("label", "ok");
        var before = Dispatches;
        using var response = await client.SendAsync(request);
        native?.ObserveResponse(response);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(before + (status == 200 ? 1 : 0), Dispatches);
        if (status == 200) Assert.Equal($"\"north west|{terms}|{value}|ok\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Schema_callback_delivers_to_webhook_and_checks_payload()
    {
        using var destination = new HttpClient();
        var payload = new global::Store.Catalog.Models.Entry { Sku = "AB" };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            global::Store.Catalog.Callbacks.SendEntry.SendAsync(destination, payload));
        destination.BaseAddress = new Uri(client.BaseAddress!, "/api/catalog/events/entry");
        var before = Dispatches;
        using var response = await global::Store.Catalog.Callbacks.SendEntry.SendAsync(destination, payload);
        native?.ObserveResponse(response);
        Assert.Equal(204, (int)response.StatusCode);
        Assert.Equal(before + 1, Dispatches);
        using var invalid = await global::Store.Catalog.Callbacks.SendEntry.SendAsync(destination, payload with { Sku = "x" });
        native?.ObserveResponse(invalid);
        Assert.Equal(400, (int)invalid.StatusCode);
        Assert.Equal(before + 1, Dispatches);
    }

    [Fact]
    public async Task Schema_structured_response_headers()
    {
        using var response = await Send("GET", "/api/catalog/headers", 204);
        Assert.Equal("offset,2,total,8", string.Join(",", response.Headers.GetValues("X-Page")));
        Assert.Equal("offset=2,total=8", string.Join(",", response.Headers.GetValues("X-Fields")));
        using var json = JsonDocument.Parse(string.Join(",", response.Headers.GetValues("X-Data")));
        Assert.Equal(8, json.RootElement.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Referenced_path_request_response_and_recursive_model_round_trip()
    {
        using var response = await Send("POST", "/api/catalog/entries", 200,
            """{"sku":"AA","children":[{"sku":"BB"}]}""", role: null);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("BB", doc.RootElement.GetProperty("children")[0].GetProperty("sku").GetString());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"sku":"A"}""")]
    [InlineData("""{"sku":"AA","children":[{"sku":"B"}]}""")]
    public async Task Referenced_schema_rejects_invalid_entries(string json) =>
        await Send("POST", "/api/catalog/entries", 400, json, dispatched: 0);
}
