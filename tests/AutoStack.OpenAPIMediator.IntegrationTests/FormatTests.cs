using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("duration", "P3DT4H", "P")]
    [InlineData("idn-email", "team@bücher.example", "team@-bücher.example")]
    [InlineData("hostname", "shop.example", "bücher.example")]
    [InlineData("idn-hostname", "bücher.example", "a..example")]
    [InlineData("ipv4", "192.0.2.1", "192.0.02.1")]
    [InlineData("ipv6", "2001:db8::1", "fe80::1%4")]
    [InlineData("iri", "https://example.org/café", "../café")]
    [InlineData("iri-reference", "../café", "bad space")]
    [InlineData("uri-template", "/orders/{id}{?limit,offset}", "/orders/{id:0}")]
    [InlineData("json-pointer", "/foo~1bar/0", "/a~2")]
    [InlineData("relative-json-pointer", "1/part", "01#")]
    [InlineData("regex", "^test+$", "[a")]
    public async Task String_format(string field, string valid, string invalid)
    {
        string Body(string value) => JsonSerializer.Serialize(new Dictionary<string, string> { [field] = value });
        await Send("POST", "formats", 204, Body(valid));
        using var rejected = await Send("POST", "formats", 400, Body(invalid), dispatched: 0);
        Assert.Contains(field, await rejected.Content.ReadAsStringAsync());
    }
}
