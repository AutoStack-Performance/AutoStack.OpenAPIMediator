using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    [InlineData("\"hello\"")]
    public async Task Required_nullable_body_preserves_present_values(string json)
    {
        var response = await Send("POST", Warehouse + "remark", 200, json);
        Assert.Equal(json, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Required_nullable_body_rejects_omission_and_invalid_strings()
    {
        await Send("POST", Warehouse + "remark", 400, dispatched: 0);
        await Send("POST", Warehouse + "remark", 400, "\"more than 12 characters\"", dispatched: 0);
    }

    [Fact]
    public async Task Free_form_map_preserves_complex_json_and_checks_property_count()
    {
        var path = Warehouse + "attributes";
        const string payload = """{"literal":null,"branch":{"A":1},"list":[null,"x",true]}""";
        var response = await Send("PUT", path, 200, payload);
        Assert.True(JsonElement.DeepEquals(JsonDocument.Parse(payload).RootElement,
            await response.Content.ReadFromJsonAsync<JsonElement>()));
        await Send("PUT", path, 400, "{}", dispatched: 0);
        await Send("PUT", path, 400, """{"a":0,"b":0,"c":0,"d":0}""", dispatched: 0);
    }
}
