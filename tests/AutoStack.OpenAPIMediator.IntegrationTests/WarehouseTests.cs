using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    private const string Warehouse = "/api/warehouse/";
    private const string Bin = Warehouse + "bins/north-east?stock-state=-1&stock-state=3";

    [Fact]
    public async Task Binds_enum_arrays_and_preserves_omitted_and_supplied_values()
    {
        var first = await Send("GET", Bin, 200, weights: "1, 2");
        var value = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, value.GetProperty("limit").GetInt32());
        Assert.Equal("north-east", value.GetProperty("zone").GetString());
        Assert.Equal("[-1,3]", value.GetProperty("states").GetRawText());
        Assert.Equal("[1,2]", value.GetProperty("weights").GetRawText());
        Assert.False(value.TryGetProperty("labels", out _));
        Assert.False(value.TryGetProperty("state", out _));
        Assert.Equal("1,2", first.Headers.GetValues("X-Flags").Single());
        Assert.False(first.Headers.Contains("X-Scale"));
        Assert.Equal("north-east", first.Headers.GetValues("X-Zone").Single());
        Assert.Equal("true", first.Headers.GetValues("X-Verified").Single());
        var second = await Send("GET", Bin + "&labels=a&labels=b&limit=5", 200, weights: "0", state: "0");
        var next = await second.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(5, next.GetProperty("limit").GetInt32());
        Assert.Equal(0, next.GetProperty("state").GetInt32());
        Assert.Equal("""["a","b"]""", next.GetProperty("labels").GetRawText());
        Assert.Equal("1.5", second.Headers.GetValues("X-Scale").Single());
    }

    [Theory]
    [InlineData(Bin, null, null)]
    [InlineData(Bin, "a", null)]
    [InlineData(Bin, "1", "2")]
    [InlineData(Bin + "&limit=6", "1", null)]
    [InlineData(Bin + "&limit=2&limit=3", "1", null)]
    [InlineData(Bin + "&stock-state=4", "1", null)]
    [InlineData(Warehouse + "bins/north-east", "1", null)]
    [InlineData(Warehouse + "bins/NorthEast?stock-state=0", "1", null)]
    public async Task Invalid_bin_values_never_dispatch(string uri, string? weights, string? state) =>
        await Send("GET", uri, 400, dispatched: 0, weights: weights, state: state);

    [Fact]
    public async Task Root_policy_is_enforced_and_json_null_is_a_real_body()
    {
        await Send("GET", Warehouse + "remark", 401, role: null, dispatched: 0);
        await Send("GET", Warehouse + "remark", 403, role: "reader", dispatched: 0);
        var response = await Send("GET", Warehouse + "remark", 200);
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("null", await response.Content.ReadAsStringAsync());
        var present = await Send("GET", Warehouse + "remark?empty=false", 200);
        Assert.Equal("in stock", await present.Content.ReadFromJsonAsync<string>());
    }

    [Theory]
    [InlineData("""{"p":0}""")]
    [InlineData("""{"q":-1}""")]
    [InlineData("""{"q":0.2}""")]
    [InlineData("{}")]
    public async Task Decimal_dictionary_rejects_invalid_values(string body) =>
        await Send("POST", Warehouse + "metrics", 400, body, dispatched: 0);

    [Fact]
    public async Task Header_only_success_is_empty()
    {
        var response = await Send("POST", Warehouse + "metrics", 202, """{"p":0.25,"q":2}""");
        Assert.Equal("2", response.Headers.GetValues("X-Count").Single());
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("""["one","two"]""")]
    [InlineData("""{"name":"nested","children":[{"name":"child"}]}""")]
    public async Task Disjoint_anyOf_round_trips(string body)
    {
        var response = await Send("POST", Warehouse + "variant", 200, body);
        Assert.True(JsonElement.DeepEquals(JsonDocument.Parse(body).RootElement,
            await response.Content.ReadFromJsonAsync<JsonElement>()));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("1")]
    [InlineData("\"false\"")]
    [InlineData("[null]")]
    [InlineData("[\"\"]")]
    [InlineData("""{"name":"a","children":[{"name":""}]}""")]
    public async Task Invalid_anyOf_cases_are_rejected(string body) =>
        await Send("POST", Warehouse + "variant", 400, body, dispatched: 0);

    [Fact]
    public async Task Recursive_validation_reports_original_paths_and_limits_errors()
    {
        await Send("POST", Warehouse + "tree", 202, """{"name":"root","children":[]}""");
        var body = JsonSerializer.Serialize(new { name = "root", children = Enumerable.Repeat(new { name = "" }, 105) });
        var response = await Send("POST", Warehouse + "tree", 400, body, dispatched: 0);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal(100, errors.EnumerateObject().Count());
        Assert.True(errors.TryGetProperty("children[0].name", out _));
        for (int i = 0; i < 70; i++) body = "{\"name\":\"a\",\"children\":[" + body + "]}";
        await Send("POST", Warehouse + "tree", 400, body, dispatched: 0);
    }
}
