using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData(1, true, "application/json", 200)]
    [InlineData(3, true, "application/json", 200)]
    [InlineData(4, true, "application/json", 400)]
    [InlineData(2, false, "application/json", 400)]
    [InlineData(2, true, "text/plain", 400)]
    public async Task Exchange_positional_parts(int count, bool origin, string media, int status)
    {
        var payload = new MultipartContent("mixed", "parts-boundary");
        var first = new StringContent("intro");
        if (origin) first.Headers.Add("X-Origin", "warehouse");
        payload.Add(first);
        for (int i = 1; i < count; i++) payload.Add(new StringContent($"\"part{i}\"", Encoding.UTF8, media));
        var response = await Exchange("POST", "parts", status, content: payload);
        if (status != 200) return;
        var result = await response.Content.ReadFromJsonAsync<string[]>();
        Assert.Equal(count, result!.Length);
        Assert.Equal("intro", result[0]);
        if (count > 1) Assert.Equal("part1", result[1]);
    }

    [Theory]
    [InlineData("pens", "1", 0, 200)]
    [InlineData("pens", "2", 2, 200)]
    [InlineData("x", "1", 0, 400)]
    [InlineData("pens", null, 0, 400)]
    [InlineData("pens", "0", 0, 400)]
    [InlineData("pens", "two", 0, 400)]
    [InlineData("pens", "2", 3, 400)]
    [InlineData("pens", "2", -1, 400)]
    public async Task Exchange_manifest(string term, string? number, int tail, int status)
    {
        var payload = new MultipartContent("related", "manifest-boundary");
        payload.Add(new StringContent(JsonSerializer.Serialize(new { term }), Encoding.UTF8, "application/json"));
        if (number != null) payload.Add(new StringContent(number));
        if (tail < 0) payload.Add(new StringContent(""));
        for (int i = 0; i < tail; i++) payload.Add(new StringContent($"label{i}"));
        using var result = await Exchange("POST", "manifest", status, content: payload);
        if (status == 200)
            Assert.Equal(new[] { term, number! }.Concat(Enumerable.Range(0, tail).Select(i => $"label{i}")),
                await result.Content.ReadFromJsonAsync<string[]>());
    }

    [Theory]
    [InlineData("valid", 200)]
    [InlineData("missing", 400)]
    [InlineData("field", 400)]
    [InlineData("duplicate", 400)]
    [InlineData("filename", 400)]
    [InlineData("badCode", 400)]
    [InlineData("badLabel", 400)]
    [InlineData("wrongMedia", 400)]
    [InlineData("unknown", 400)]
    public async Task Exchange_nested_multipart(string variant, int status)
    {
        var body = new MultipartFormDataContent();
        var recipient = new MultipartFormDataContent();
        recipient.Add(new StringContent(variant == "field" ? "a" : "Alex"), "name");
        recipient.Add(new StringContent(variant == "badCode" ? "0" : "4", Encoding.UTF8, "application/json"), "code");
        if (variant == "duplicate") recipient.Add(new StringContent("Also"), "name");
        body.Add(recipient, "recipient");
        var labels = new MultipartContent("mixed");
        labels.Add(new StringContent("first"));
        labels.Add(new StringContent(variant == "badLabel" ? "null" : "\"last\"", Encoding.UTF8, "application/json"));
        body.Add(labels, "labels");
        if (variant != "missing")
        {
            var document = new ByteArrayContent([0, 1, 2, 255]);
            document.Headers.ContentType = new(variant == "wrongMedia" ? "text/plain" : "application/octet-stream");
            body.Add(document, variant == "filename" ? "other" : "document", "handout.bin");
        }
        if (variant == "unknown") body.Add(new StringContent("extra"), "other");
        var response = await Exchange("POST", "parcel", status, content: body);
        if (status != 200) return;
        var result = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("AAEC/w==", result.GetProperty("document").GetString());
        Assert.Equal(4, result.GetProperty("recipient").GetProperty("code").GetInt32());
        Assert.Equal("""["first","last"]""", result.GetProperty("labels").GetRawText());
    }

    [Theory]
    [InlineData("multipart/mixed")]
    [InlineData("multipart/mixed; boundary=oops")]
    public async Task Exchange_invalid_boundary(string media)
    {
        var payload = new StringContent("malformed");
        payload.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(media);
        await Exchange("POST", "parts", 400, content: payload);
    }
}
