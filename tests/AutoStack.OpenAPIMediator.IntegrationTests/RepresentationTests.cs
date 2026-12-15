using System.Net.Http.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData(0, "text/plain", 200, "text/plain")]
    [InlineData(1, "application/json", 200, "application/json")]
    [InlineData(2, "*/*", 200, "application/octet-stream")]
    [InlineData(3, "*/*", 204, null)]
    [InlineData(4, "application/json", 202, "application/json")]
    [InlineData(0, "application/json", 406, null)]
    [InlineData(1, "application/json;q=0, */*", 406, null)]
    [InlineData(2, "text/plain", 406, null)]
    public async Task Representation_status_and_media(int mode, string accept, int status, string? media)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"representations?mode={mode}");
        request.Headers.Add("X-Store-Role", "reader");
        request.Headers.Add("Accept", accept);
        var before = Dispatches;
        using var response = await client.SendAsync(request);
        native?.ObserveResponse(response);
        Assert.Equal(before + 1, Dispatches);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(media, response.Content.Headers.ContentType?.MediaType);
        if (status == 202) Assert.Equal("next", Assert.Single(response.Headers.GetValues("X-Queue")));
        else Assert.False(response.Headers.Contains("X-Queue"));
        if (media == null) Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        else if (media == "text/plain") Assert.Equal("text", await response.Content.ReadAsStringAsync());
        else if (media == "application/json") Assert.Equal(mode == 1 ? "json" : "queued", await response.Content.ReadFromJsonAsync<string>());
        else Assert.Equal(new byte[] { 1, 2, 3 }, await response.Content.ReadAsByteArrayAsync());
    }
}
