using System.Text;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("application/json", """{"value":"ab"}""", 200)]
    [InlineData("application/xml", "<label><value>ab</value></label>", 200)]
    [InlineData("text/plain", "ab", 200)]
    [InlineData("application/x-www-form-urlencoded", "value=ab", 200)]
    [InlineData("multipart/form-data", "ab", 200)]
    [InlineData("application/octet-stream", "ab", 200)]
    [InlineData("application/json", """{"value":"a"}""", 400)]
    [InlineData("application/json", """null""", 400)]
    [InlineData("application/xml", "<label><value>a</value></label>", 400)]
    [InlineData("text/plain", "a", 400)]
    [InlineData("application/x-www-form-urlencoded", "value=a", 400)]
    [InlineData("multipart/form-data", "a", 400)]
    [InlineData("text/html", "ab", 415)]
    public async Task Body_choice(string media, string value, int status)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "labels");
        request.Headers.Add("X-Store-Role", "reader");
        if (media == "multipart/form-data")
        {
            var form = new MultipartFormDataContent();
            form.Add(new StringContent(value), "value");
            request.Content = form;
        }
        else request.Content = new StringContent(value, Encoding.UTF8, media);
        var before = Dispatches;
        using var response = await client.SendAsync(request);
        native?.ObserveResponse(response);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(before + (status == 200 ? 1 : 0), Dispatches);
        if (status == 200)
        {
            Assert.Equal("text/plain", response.Content.Headers.ContentType!.MediaType);
            Assert.Equal(media == "application/octet-stream"
                ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("ab"u8)) : "ab",
                await response.Content.ReadAsStringAsync());
        }
    }
}
