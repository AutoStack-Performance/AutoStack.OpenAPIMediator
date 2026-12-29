using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    private const string Vendor = "application/vnd.store.batch+json";
    private const string Batch = """
        {
          "issued":"2026-10-03T12:00:00+02:00", "day":"2026-10-03", "time":"13:45:30",
          "link":"https://example.org/item/1", "data":"AQID", "ratio":1, "total":9.5,
          "price":5.25, "sequence":9223372036854775807, "secret":"ok", "memo":null,
          "raw":{"a":[true,1,"x"]}, "matrix":[[],[1,2]]
        }
        """;

    [Fact]
    public async Task Vendor_json_round_trips_formats_and_separates_input_and_output()
    {
        var response = await Send("POST", Warehouse + "batches", 201, Batch, media: Vendor);
        Assert.Equal(Vendor, response.Content.Headers.ContentType!.MediaType);
        var output = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEqual(Guid.Empty, output.GetProperty("id").GetGuid());
        Assert.Equal(Warehouse + "batches/" + output.GetProperty("id").GetGuid(), response.Headers.Location?.OriginalString);
        Assert.True(Guid.TryParseExact(Assert.Single(response.Headers.GetValues("X-Correlation-Id")), "D", out _));
        Assert.False(output.TryGetProperty("secret", out _));
        foreach (var property in JsonDocument.Parse(Batch).RootElement.EnumerateObject())
            if (property.Name != "secret")
                Assert.True(JsonElement.DeepEquals(property.Value, output.GetProperty(property.Name)), property.Name);
    }

    [Fact]
    public async Task Batch_correlation_is_validated_and_written_once_outside_the_application_message()
    {
        var id = Guid.NewGuid().ToString("D");
        using var response = await Send("POST", Warehouse + "batches", 201, Batch, media: Vendor, correlation: id);
        Assert.Equal(id, Assert.Single(response.Headers.GetValues("X-Correlation-Id")));
        using var invalid = await Send("POST", Warehouse + "batches", 400, Batch, media: Vendor,
            correlation: "invalid", dispatched: 0);
        Assert.False(invalid.Headers.Contains("X-Correlation-Id"));
        using var duplicate = await Send("POST", Warehouse + "batches", 400, Batch, media: Vendor,
            correlation: $"{id}, {id}", dispatched: 0);
        Assert.Single(typeof(Store.Warehouse.Commands.RegisterBatchCommand).GetProperties());
    }

    [Theory]
    [InlineData("id", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("memo", null)]
    [InlineData("secret", "\"x\"")]
    [InlineData("issued", "\"tomorrow\"")]
    [InlineData("day", "\"2026-02-29\"")]
    [InlineData("time", "\"25:01\"")]
    [InlineData("data", "\"@@@\"")]
    [InlineData("link", "\"relative\"")]
    [InlineData("price", "1.001")]
    [InlineData("ratio", "-0.1")]
    [InlineData("ratio", "1.1")]
    [InlineData("total", "10")]
    [InlineData("matrix", "[null]")]
    [InlineData("sequence", "9223372036854775808")]
    public async Task Rejects_invalid_formats_and_directional_fields(string name, string? value)
    {
        var body = JsonNode.Parse(Batch)!.AsObject();
        if (value == null) body.Remove(name);
        else body[name] = JsonNode.Parse(value);
        await Send("POST", Warehouse + "batches", 400, body.ToJsonString(), dispatched: 0, media: Vendor);
    }

    [Fact]
    public async Task Enforces_declared_media_and_optional_body_presence()
    {
        await Send("POST", Warehouse + "batches", 415, Batch, dispatched: 0);
        await Send("POST", "orders", 415, Valid, dispatched: 0, media: Vendor);
        await Send("POST", "orders/search", 400, "null", dispatched: 0);
        await Send("POST", "orders/search", 200);
    }
}
