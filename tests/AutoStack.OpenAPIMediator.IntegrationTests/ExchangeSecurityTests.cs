using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.OpenApi.YamlReader;
using SharpYaml.Serialization;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed class ExchangeSecurityTests(SecurityHost host) : IClassFixture<SecurityHost>
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed record Scenario(int Status, string? Token, string? Role, string? Session, string? Key,
        string? Subject, string? Certificate, string? Transport, string? Basic);

    public static IEnumerable<object[]> Cases()
    {
        foreach (var file in new[] { "store.openapi.yaml", "store32.openapi.yaml", "warehouse.openapi.json" })
            foreach (var row in ReadCases(file)) yield return row;
    }

    private static IEnumerable<object[]> ReadCases(string file)
    {
        var yaml = new YamlStream();
        using var input = File.OpenText(Path.Combine(AppContext.BaseDirectory, file));
        yaml.Load(input);
        var document = YamlConverter.ToJsonNode(yaml.Documents.Single())!;
        var prefix = document["x-openapi-mediator"]?["routePrefix"]?.GetValue<string>()
            ?? document["servers"]![0]!["url"]!.GetValue<string>();
        foreach (var (path, item) in document["paths"]!.AsObject())
        {
            if (!path.StartsWith("/access/", StringComparison.Ordinal)) continue;
            var cases = item!["get"]!["x-security-cases"]?.AsArray();
            if (cases is not { Count: > 0 }) throw new InvalidDataException("Missing access cases for " + path);
            foreach (var row in cases) yield return [prefix + path, row!.ToJsonString()];
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Exchange_security(string path, string json)
    {
        var test = JsonSerializer.Deserialize<Scenario>(json, JsonSerializerOptions.Web)!;
        using var request = new HttpRequestMessage(HttpMethod.Get, path + (test.Key == null ? "" : "?key=" + test.Key));
        if (test.Token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SecurityHost.Token(test.Token));
        if (test.Role != null) request.Headers.Add("X-Store-Role", test.Role);
        if (test.Session != null) request.Headers.Add("Cookie", "store-session=" + test.Session);
        if (test.Basic != null)
        {
            string credential = test.Basic switch
            {
                "wrong" => host.Credential + "x",
                "valid" or "lowercase" or "malformed" => host.Credential,
                _ => throw new InvalidDataException(test.Basic)
            };
            var value = test.Basic == "malformed" ? "***" : Convert.ToBase64String(Encoding.UTF8.GetBytes(credential));
            request.Headers.Authorization = new AuthenticationHeaderValue(test.Basic == "lowercase" ? "basic" : "Basic", value);
        }
        int before = host.Dispatches;
        using var response = await host.GetClient(test.Certificate ?? test.Transport).SendAsync(request);
        host.ObserveResponse(response);
        Assert.Equal(test.Status, (int)response.StatusCode);
        Assert.Equal(before + (test.Status == 204 ? 1 : 0), host.Dispatches);
        if (test.Subject != null)
            Assert.Equal(test.Subject, NativeStore.Enabled
                ? Uri.UnescapeDataString(response.Headers.GetValues("X-Store-Subject").Single())
                : response.Headers.GetValues("X-Test-Subject").Single());
        if (test.Status == 401 && path.EndsWith("/basic", StringComparison.Ordinal) && test.Transport != "http")
            Assert.Equal("Basic", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        if (test.Status == 401 && path.EndsWith("/inventory", StringComparison.Ordinal))
            Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
    }
}
