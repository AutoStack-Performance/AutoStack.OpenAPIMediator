using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData(-1, 400)]
    [InlineData(0, 201)]
    [InlineData(1, 201)]
    [InlineData(2, 201)]
    [InlineData(3, 400)]
    public async Task Existing_revision_enum_preserves_numeric_members_and_rejects_undefined_values(int revision, int status)
    {
        using var response = await Send("POST", "orders", status,
            $$$"""{"reference":"abc","quantity":1,"metadata":{"source":null,"revision":{{{revision}}}}}""",
            dispatched: status == 201 ? 1 : 0);
    }

    [Fact]
    public async Task Document_validation_hook_returns_field_errors_before_dispatch()
    {
        var before = Dispatches;
        using var response = await Send("GET", "orders?limit=0", 400, dispatched: 0);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Invalid store request", body.GetProperty("title").GetString());
        Assert.Equal("/api/v1/orders", body.GetProperty("instance").GetString());
        Assert.True(body.GetProperty("errors").TryGetProperty("limit", out _));
        Assert.Equal(before, Dispatches);
    }

    [Fact]
    public async Task Absent_tags_are_not_serialized_as_null()
    {
        var response = await Send("POST", "orders", 201, """{"reference":"abc","quantity":1}""");
        var data = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(data.TryGetProperty("tags", out _));
    }

    [Theory]
    [InlineData("""{"reference":"abc","quantity":1,"metadata":{}}""", null)]
    [InlineData("""{"reference":"abc","quantity":1,"metadata":{"source":"abc"}}""", "metadata.source")]
    [InlineData("""{"reference":"abc","quantity":1,"metadata":{"source":null,"revision":3}}""", null)]
    [InlineData("""{"reference":"abc","quantity":1,"weights":{}}""", "weights")]
    [InlineData("""{"reference":"abc","quantity":1,"weights":{"a":0}}""", "weights.a")]
    [InlineData("""{"reference":"abc","quantity":1,"weights":{"a":1e150}}""", "weights.a")]
    [InlineData("""{"reference":"abc","quantity":1,"weights":{"a":2.1}}""", "weights.a")]
    [InlineData("""{"reference":"abc","quantity":1,"labels":{"a":"x"}}""", "labels.a")]
    [InlineData("""{"reference":"abc","quantity":1,"labels":{"a":42}}""", "labels.a")]
    [InlineData("""{"reference":"abc","quantity":1,"labels":{"primary":"a","a":"aa","b":"bb","c":"cc"}}""", "labels")]
    [InlineData("""{"reference":"abc","quantity":"1"}""", null)]
    [InlineData("""{"reference":"abc","quantity":1,"delivery":{"pickup":"x"}}""", "delivery.pickup")]
    [InlineData("""{"reference":"abc","quantity":1,"delivery":{"shipTo":{"email":"bad"}}}""", "delivery.shipTo.email")]
    [InlineData("""{"reference":"abc","quantity":1,"delivery":{}}""", null)]
    [InlineData("""{"reference":"abc","quantity":1,"delivery":{"pickup":"yes","shipTo":{"email":"a@example.org"}}}""", null)]
    [InlineData("""{"reference":"abc","quantity":1,"metadata":{"source":"!"}}""", "metadata.source")]
    [InlineData("{}", null)]
    [InlineData("{", null)]
    [InlineData(null, null)]
    [InlineData("""{"reference":"ab","quantity":1}""", "reference")]
    [InlineData("""{"reference":"bad space","quantity":1}""", "reference")]
    [InlineData("""{"reference":"abc","quantity":0}""", "quantity")]
    [InlineData("""{"reference":"abc","quantity":101}""", "quantity")]
    [InlineData("""{"reference":"abc","quantity":5,"extra":1}""", null)]
    [InlineData("""{"reference":null,"quantity":1}""", null)]
    [InlineData("""{"reference":"abc","quantity":1,"tags":null}""", null)]
    [InlineData("""{"reference":"abc","quantity":1,"tags":["aa","aa"]}""", "tags")]
    [InlineData("""{"reference":"abc","quantity":1,"tags":["a"]}""", "tags[0]")]
    [InlineData("""{"reference":"abc","quantity":1,"address":{"email":"bad"}}""", "address.email")]
    public async Task Rejects_invalid_orders_before_dispatch(string? json, string? path)
    {
        var response = await Send("POST", "orders", 400, json, dispatched: 0);
        if (path == null) return;
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty(path, out _));
    }

    [Theory]
    [InlineData("""{"pickup":"store"}""")]
    [InlineData("""{"shipTo":{"email":"user@example.org"}}""")]
    public async Task Accepts_identifiable_object_shapes(string delivery) =>
        await Send("POST", "orders", 201, """{"reference":"abc","quantity":1,"delivery":VALUE}""".Replace("VALUE", delivery));

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    [InlineData("\"😀😀\"")]
    public async Task Accepts_nullable_required_values_and_valid_extensions(string source)
    {
        var body = """
            {"reference":"abc","quantity":1,"weights":{"a":1.5},"labels":{"primary":"x","extra":"ok"},
             "metadata":{"source":VALUE,"enabled":false,"revision":0}}
            """.Replace("VALUE", source);
        await Send("POST", "orders", 201, body);
    }

    [Theory]
    [InlineData("""{"term":-1}""")]
    [InlineData("""{"term":""}""")]
    public async Task Enforces_constraints_on_disjoint_unions(string json) =>
        await Send("POST", "orders/search", 400, json, dispatched: 0);

    [Fact]
    public async Task Rejects_wrong_media_type_and_bad_bindings()
    {
        await Send("POST", "orders", 415, Valid, dispatched: 0, media: "text/plain");
        foreach (var path in new[] { "orders?limit=0", "orders?limit=bad", "orders?status=Unknown",
            "orders?status=1", "orders?cursor=-1", "orders/not-a-guid" })
            await Send("GET", path, 400, dispatched: 0);
    }

    [Theory]
    [InlineData("""{"token":"ab"}""")]
    [InlineData("""{"kind":"invalid","token":"ab"}""")]
    [InlineData("""{"kind":"card","kind":"card","token":"ab"}""")]
    [InlineData("""{"kind":"card","reference":"abc"}""")]
    [InlineData("""{"kind":"card","token":"a"}""")]
    public async Task Rejects_invalid_payment_cases(string json) =>
        await Send("POST", "payments", 400, json, dispatched: 0);
}
