using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Fact]
    public async Task Rejects_separate_scalar_header_lines_before_binding()
    {
        var endpoint = Routes.Single(r => r.RoutePattern.RawText == "/api/catalog/wire/simpleheaderCompactString");
        await using var scope = app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Method = HttpMethods.Get;
        context.Request.Headers["item"] = new[] { "red", "red" };
        var before = Orders.Dispatches;
        await endpoint.RequestDelegate!(context);
        Assert.Equal(400, context.Response.StatusCode);
        Assert.Equal(before, Orders.Dispatches);
    }

    [Theory]
    [InlineData("simpleheaderCompactString", "red", "red", 400)]
    [InlineData("simpleheaderExplodedString", "red", "tan", 400)]
    [InlineData("simpleheaderCompactString", "red, tan", null, 400)]
    [InlineData("simpleheaderCompactString", "\"red,tan\"", null, 200)]
    [InlineData("simpleheaderCompactArray", "red", "tan", 200)]
    public async Task Header_cardinality_follows_the_schema(string path, string first, string? second, int status)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/catalog/wire/" + path);
        request.Headers.Add("item", first);
        if (second != null) request.Headers.Add("ITEM", second);
        var before = Dispatches;
        using var response = await client.SendAsync(request);
        native?.ObserveResponse(response);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(before + (status == 200 ? 1 : 0), Dispatches);
    }

    [Theory]
    [InlineData("region=north; region=south", "ok", """{"x":1}""")]
    [InlineData("region=north", "ok,other", """{"x":1}""")]
    [InlineData("region=north", "ok", """{"x":1,"x":2}""")]
    public async Task Rejects_duplicate_mixed_parameters(string cookie, string label, string point)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/catalog/mixed?point=" + Uri.EscapeDataString(point));
        request.Headers.Add("Cookie", cookie);
        request.Headers.Add("label", label);
        var before = Dispatches;
        using var response = await client.SendAsync(request);
        native?.ObserveResponse(response);
        Assert.Equal(400, (int)response.StatusCode);
        Assert.Equal(before, Dispatches);
    }

    [Theory]
    [InlineData("""{"reference":"abc","quantity":1,"quantity":2}""")]
    [InlineData("""{"reference":"abc","quantity":1,"qu\u0061ntity":1}""")]
    public async Task Rejects_repeated_json_members(string json) =>
        await Send("POST", "orders", 400, json, dispatched: 0);
}
