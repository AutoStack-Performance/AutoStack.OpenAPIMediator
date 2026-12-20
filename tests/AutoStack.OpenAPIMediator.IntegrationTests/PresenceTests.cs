using System.Net.Http.Json;
using System.Text.Json;
using Store.Warehouse.Results;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Fact]
    public void Stored_outcomes_preserve_null_success_and_typed_failure()
    {
        WriteRemarkResult success = new WriteRemarkSuccess(null);
        WriteRemarkResult conflict = new WriteRemarkConflict("reserved_remark");
        var replay = JsonSerializer.Deserialize<WriteRemarkResult>(JsonSerializer.Serialize(success));
        Assert.Null(Assert.IsType<WriteRemarkSuccess>(replay.Value).Body);
        replay = JsonSerializer.Deserialize<WriteRemarkResult>(JsonSerializer.Serialize(conflict));
        Assert.Equal("reserved_remark", Assert.IsType<WriteRemarkConflict>(replay.Value).Code);
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(default(WriteRemarkResult)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"status":409,"body":null}""")]
    [InlineData("""{"status":418,"body":{}}""")]
    public void Invalid_stored_outcomes_are_rejected(string json) =>
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WriteRemarkResult>(json));

    [Fact]
    public async Task Typed_conflict_returns_problem_details_without_the_union_envelope()
    {
        var response = await Send("POST", Warehouse + "remark", 409, "\"reserved\"", dispatched: 1);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("reserved_remark", json.RootElement.GetProperty("code").GetString());
        Assert.Equal("The remark is reserved.", json.RootElement.GetProperty("title").GetString());
        Assert.False(json.RootElement.TryGetProperty("body", out _));
    }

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
