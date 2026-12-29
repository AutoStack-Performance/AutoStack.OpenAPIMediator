using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("""{"term":"x+y%20"}""", 200)]
    [InlineData("""{"term":"okay","term":"also"}""", 400)]
    [InlineData("""{"term":"x"}""", 400)]
    [InlineData("""{"term":"okay","limit":21}""", 400)]
    [InlineData("{}", 400)]
    [InlineData("null", 400)]
    [InlineData("term=okay", 400)]
    [InlineData("", 400)]
    public async Task Exchange_json_querystring(string json, int status)
    {
        using var result = await Exchange("GET", "selection-json?" + Uri.EscapeDataString(json), status);
        if (status == 200)
            Assert.Equal("x+y%20", (await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("term").GetString());
    }

    [Theory]
    [InlineData("$.store.books[*]", 200)]
    [InlineData("$['a+b'][0]", 200)]
    [InlineData("store.books", 400)]
    [InlineData("", 400)]
    public async Task Exchange_jsonpath(string expression, int status)
    {
        using var response = await Exchange("GET", "search-path?" + Uri.EscapeDataString(expression), status);
        if (status == 200) Assert.Equal(expression, await response.Content.ReadFromJsonAsync<string>());
    }

    [Theory]
    [InlineData("a%7Cb%7Cc", """{"term":"a+b"}""", 200)]
    [InlineData("a%7Cb%7Cc%7Cd", """{"term":"a+b"}""", 400)]
    [InlineData("a%7C", """{"term":"a+b"}""", 400)]
    [InlineData("a&tags=b", """{"term":"a+b"}""", 400)]
    [InlineData("a", """{"term":"a"}""", 400)]
    [InlineData("a", "null", 400)]
    [InlineData("a", "bad", 400)]
    public async Task Exchange_query_encoding(string tags, string filter, int status)
    {
        using var response = await Exchange("GET", "encoded?tags=" + tags + "&filter=" + Uri.EscapeDataString(filter), status);
        if (status != 200) return;
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("a+b", body.GetProperty("filter").GetProperty("term").GetString());
        Assert.Equal(["a", "b", "c"], body.GetProperty("tags").Deserialize<string[]>()!);
    }

    [Fact]
    public async Task Exchange_trace() => await Exchange("TRACE", "trace", 204);

    [Theory]
    [InlineData("greeting=a%2Cb+; code=0; decoded=a%2Cb+; labels=x; labels=y", "x:y|a%2Cb+|0|a,b+|x|y")]
    [InlineData("code=2; greeting=\"a=b\"; other=4", "x:y|\"a=b\"|2|")]
    [InlineData("greeting=hi; code=-1", null)]
    [InlineData("greeting=hi; code=x", null)]
    [InlineData("greeting=hi; greeting=hi; code=2", null)]
    [InlineData("greeting=; code=1", null)]
    [InlineData("Greeting=hi; code=2", null)]
    [InlineData("greeting=hi; code=1; labels=a; labels=b; labels=c; labels=d", null)]
    [InlineData("something=else", null)]
    public async Task Exchange_exploded_cookies(string cookie, string? expected)
    {
        using var result = await Exchange("GET", "cookies/x:y", expected == null ? 400 : 200, cookie: cookie);
        if (expected != null) Assert.Equal(expected.Split('|'), await result.Content.ReadFromJsonAsync<string[]>());
    }

    [Theory]
    [InlineData("settings=greeting,a%2Cb,code,2; labels=alpha,beta", "a%2Cb|2|alpha|beta")]
    [InlineData("settings=code,0,greeting,hello", "hello|0")]
    [InlineData("settings=code,0,greeting", null)]
    [InlineData("settings=code,0,code,1,greeting,x", null)]
    [InlineData("settings=code,0,greeting,x,extra,y", null)]
    [InlineData("settings=code,0,greeting,x; labels=a; labels=b", null)]
    public async Task Exchange_compact_cookies(string cookie, string? expected)
    {
        using var result = await Exchange("GET", "compact", expected == null ? 400 : 200, cookie: cookie);
        if (expected != null) Assert.Equal(expected.Split('|'), await result.Content.ReadFromJsonAsync<string[]>());
    }
}
