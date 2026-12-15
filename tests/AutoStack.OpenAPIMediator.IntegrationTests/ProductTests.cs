using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    private const string ProductMedia = "application/vnd.store.product+json";
    private const string ProductBody = """{"sku":"pen","secret":"ok"}""";

    [Theory]
    [InlineData("sku", "\"a\"")]
    [InlineData("sku", "\"abcdefghij\"")]
    [InlineData("note", "null")]
    [InlineData("note", "\"\"")]
    [InlineData("active", "false")]
    [InlineData("revision", "0")]
    [InlineData("revision", "10")]
    [InlineData("discount", "0.5")]
    [InlineData("price", "0.01")]
    [InlineData("size", "123.125")]
    [InlineData("stamp", "\"2026-10-01T09:10:11+02:00\"")]
    [InlineData("day", "\"2024-02-29\"")]
    [InlineData("time", "\"13:14:15\"")]
    [InlineData("url", "\"https://example.org/a\"")]
    [InlineData("relative", "\"../items/4\"")]
    [InlineData("attachment", "\"AQID\"")]
    [InlineData("categories", "[\"a\"]")]
    [InlineData("categories", "[\"a\",\"b\"]")]
    [InlineData("levels", "[-1,0,2]")]
    [InlineData("metadata", """{"key":null}""")]
    [InlineData("metadata", """{"a":true,"b":[1,2]}""")]
    [InlineData("anything", """{"nested":[false,42,null]}""")]
    [InlineData("child", """{"title":"a","children":[{"title":"b"}]}""")]
    public async Task Product_round_trips_each_valid_field(string field, string value)
    {
        var request = JsonNode.Parse(ProductBody)!.AsObject();
        request[field] = JsonNode.Parse(value);
        var response = await Send("POST", "checks", 202, request.ToJsonString(), media: ProductMedia);
        Assert.Equal(ProductMedia, response.Content.Headers.ContentType!.MediaType);
        var output = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEqual(Guid.Empty, output.GetProperty("id").GetGuid());
        Assert.False(output.TryGetProperty("secret", out _));
        Assert.True(JsonElement.DeepEquals(JsonDocument.Parse(value).RootElement, output.GetProperty(field)),
            output.GetRawText());
    }

    [Theory]
    [InlineData("id", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("unexpected", "true")]
    [InlineData("secret", null)]
    [InlineData("secret", "\"x\"")]
    [InlineData("sku", null)]
    [InlineData("sku", "null")]
    [InlineData("sku", "\"\"")]
    [InlineData("sku", "\"abcdefghijk\"")]
    [InlineData("sku", "\"Pen\"")]
    [InlineData("note", "1")]
    [InlineData("active", "null")]
    [InlineData("active", "\"true\"")]
    [InlineData("revision", "-1")]
    [InlineData("revision", "11")]
    [InlineData("revision", "0.5")]
    [InlineData("revision", "\"3\"")]
    [InlineData("discount", "0")]
    [InlineData("discount", "1")]
    [InlineData("price", "1.005")]
    [InlineData("size", "1e400")]
    [InlineData("stamp", "\"not-a-date\"")]
    [InlineData("day", "\"2025-02-29\"")]
    [InlineData("time", "\"24:00:00\"")]
    [InlineData("url", "\"/path\"")]
    [InlineData("relative", "\"bad path\"")]
    [InlineData("attachment", "\"@@@\"")]
    [InlineData("categories", "[]")]
    [InlineData("categories", "[null]")]
    [InlineData("categories", "[\"a\",\"a\"]")]
    [InlineData("categories", "[\"a\",\"b\",\"c\"]")]
    [InlineData("levels", "[-2]")]
    [InlineData("levels", "[\"0\"]")]
    [InlineData("metadata", "{}")]
    [InlineData("metadata", """{"a":0,"b":1,"c":2}""")]
    [InlineData("child", """{"title":"a","children":[{}]}""")]
    [InlineData("child", """{"title":"a","children":[null]}""")]
    public async Task Product_rejects_each_invalid_field(string field, string? value)
    {
        var request = JsonNode.Parse(ProductBody)!.AsObject();
        if (value == null) request.Remove(field);
        else request[field] = JsonNode.Parse(value);
        await Send("POST", "checks", 400, request.ToJsonString(), media: ProductMedia, dispatched: 0);
    }

    [Theory]
    [InlineData(null, ProductMedia, 401)]
    [InlineData("reader", ProductMedia, 403)]
    [InlineData("writer", "application/json", 415)]
    [InlineData("writer", "text/plain", 415)]
    public async Task Product_policy_and_media_failures_short_circuit(string? role, string media, int status) =>
        await Send("POST", "checks", status, ProductBody, role, media: media, dispatched: 0);
}
