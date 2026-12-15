using System.Net.Http.Json;
using System.Security.Cryptography;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("application/octet-stream", 0)]
    [InlineData("application/octet-stream", 8388621)]
    [InlineData("application/pdf", 257)]
    public async Task Binary_upload(string media, int size)
    {
        var bytes = new byte[size];
        new Random(42).NextBytes(bytes);
        using var request = new HttpRequestMessage(HttpMethod.Post, "files/hash");
        request.Headers.Add("X-Store-Role", "writer");
        request.Content = new StreamContent(new MemoryStream(bytes));
        request.Content.Headers.ContentType = new(media);
        if (size > 0) request.Headers.TransferEncodingChunked = true;
        int before = Dispatches;
        using var response = await client.SendAsync(request);
        native?.ObserveResponse(response);
        response.EnsureSuccessStatusCode();
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), await response.Content.ReadFromJsonAsync<string>());
        Assert.Equal(before + 1, Dispatches);
    }

    [Theory]
    [InlineData("valid", 200)]
    [InlineData("no-images", 200)]
    [InlineData("missing", 400)]
    [InlineData("duplicate", 400)]
    [InlineData("empty", 400)]
    [InlineData("wrong-content", 400)]
    [InlineData("wrong-image", 400)]
    [InlineData("extra", 400)]
    [InlineData("short-title", 400)]
    [InlineData("missing-title", 400)]
    [InlineData("too-many", 400)]
    public async Task Binary_form(string variant, int status)
    {
        using var form = new MultipartFormDataContent();
        void File(string field, string media, byte[] data)
        {
            var part = new ByteArrayContent(data);
            part.Headers.ContentType = new(media);
            form.Add(part, field, "sample.bin");
        }
        if (variant != "missing-title") form.Add(new StringContent(variant == "short-title" ? "a" : "Test"), "title");
        byte[] bytes = [0, 255, 128, 1];
        if (variant != "missing") File("document", variant == "wrong-content" ? "text/plain" : "application/pdf", variant == "empty" ? [] : bytes);
        if (variant == "duplicate") File("document", "application/pdf", bytes);
        if (variant == "extra") File("extra", "application/pdf", bytes);
        if (variant != "no-images")
        {
            File("images", variant == "wrong-image" ? "application/pdf" : "image/png", [0, 1]);
            File("images", "image/jpeg", [2]);
            if (variant == "too-many") File("images", "image/png", [3]);
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, "files/form") { Content = form };
        request.Headers.Add("X-Store-Role", "writer");
        int before = Dispatches;
        using var response = await client.SendAsync(request);
        native?.ObserveResponse(response);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(before + (status == 200 ? 1 : 0), Dispatches);
        if (status == 200)
        {
            var images = variant == "no-images" ? "" : "image/png:2,image/jpeg:1";
            Assert.Equal($"Test|sample.bin|{Convert.ToHexString(SHA256.HashData(bytes))}|{images}",
                await response.Content.ReadFromJsonAsync<string>());
        }
    }

    [Theory]
    [InlineData(1, false, 400)]
    [InlineData(1, true, 400)]
    [InlineData(2, true, 200)]
    [InlineData(1024, true, 200)]
    [InlineData(1025, true, 400)]
    [InlineData(1025, false, 400)]
    public async Task Binary_size_boundaries(int length, bool chunked, int status)
    {
        byte[] data = new byte[length];
        using var request = new HttpRequestMessage(HttpMethod.Post, "files/hash");
        request.Headers.Add("X-Store-Role", "writer");
        request.Content = new ByteArrayContent(data);
        request.Content.Headers.ContentType = new("application/pdf");
        request.Headers.TransferEncodingChunked = chunked;
        var before = Dispatches;
        using var response = await client.SendAsync(request);
        native?.ObserveResponse(response);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(before + (status == 200 ? 1 : 0), Dispatches);
        if (status == 200) Assert.Equal(Convert.ToHexString(SHA256.HashData(data)), await response.Content.ReadFromJsonAsync<string>());
    }

    [Fact]
    public async Task Binary_rejected_before_dispatch()
    {
        await Send("POST", "files/hash", 415, "wrong", dispatched: 0);
        await Send("POST", "files/hash", 400, dispatched: 0);
        await Send("GET", "exports/example", 401, role: null, dispatched: 0);
    }

    [Theory]
    [InlineData(1, 3, 206, "xam", "bytes 1-3/7")]
    [InlineData(5, 99, 206, "le", "bytes 5-6/7")]
    [InlineData(99, 100, 416, "", "bytes */7")]
    public async Task Binary_download_range(int first, int last, int status, string expected, string range)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "exports/example");
        request.Headers.Add("X-Store-Role", "reader");
        request.Headers.Range = new(first, last);
        int before = Dispatches;
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        native?.ObserveResponse(response);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(expected, await response.Content.ReadAsStringAsync());
        Assert.Equal(range, response.Content.Headers.ContentRange?.ToString());
        Assert.Equal(before + 1, Dispatches);
    }
}
