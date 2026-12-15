using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("north-east", "a", "", 2)]
    [InlineData("south", "a,b", "&limit=4", 4)]
    public async Task Stock_combines_overrides_with_enum_and_array_styles(string zone, string tags, string extra, int limit)
    {
        var response = await Send("GET", $"checks/{zone}?level=0&level=-1{extra}", 200, tags: tags);
        Assert.Equal(zone, response.Headers.GetValues("X-Zone").Single());
        Assert.Equal(tags, response.Headers.GetValues("X-Tags").Single());
        var stock = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(limit, stock.GetProperty("limit").GetInt32());
        Assert.Equal("[0,-1]", stock.GetProperty("level").GetRawText());
    }

    [Theory]
    [InlineData("north-east?level=0", null)]
    [InlineData("north-east?level=0", "")]
    [InlineData("north-east", "a")]
    [InlineData("north-east?level=3", "a")]
    [InlineData("north-east?level=0,-1", "a")]
    [InlineData("NorthEast?level=0", "a")]
    [InlineData("south?level=0&limit=0", "a")]
    [InlineData("south?level=0&limit=1&limit=1", "a")]
    public async Task Stock_rejects_wrong_wire_representation(string path, string? tags) =>
        await Send("GET", "checks/" + path, 400, tags: tags, dispatched: 0);
}
