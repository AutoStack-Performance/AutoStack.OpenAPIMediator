using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.DataProtection;
using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Fact]
    public async Task Scalar_serves_the_embedded_32_contract_on_this_origin()
    {
        var page = await client.GetStringAsync("/scalar/");
        Assert.Contains("Store API Reference", page);
        Assert.Contains("openapi/v1.json", page);
        using var doc = JsonDocument.Parse(await client.GetByteArrayAsync("/openapi/v1.json"));
        var root = doc.RootElement;
        Assert.Equal("3.2.0", root.GetProperty("openapi").GetString());
        Assert.Equal("/", root.GetProperty("servers")[0].GetProperty("url").GetString());
        Assert.Equal("#/components/securitySchemes/Shop", root.GetProperty("components").GetProperty("securitySchemes")
            .GetProperty("ShopAlias").GetProperty("$ref").GetString());
        Assert.DoesNotContain(root.GetProperty("tags").EnumerateArray(),
            tag => tag.GetProperty("name").GetString()!.EndsWith("Endpoint", StringComparison.Ordinal));
        var paths = root.GetProperty("paths");
        Assert.True(paths.GetProperty("/api/v1/orders").TryGetProperty("get", out _));
        Assert.True(paths.GetProperty("/api/exchange/catalog").TryGetProperty("query", out _));
        Assert.False(paths.TryGetProperty("/openapi/v1.json", out _));
    }

    [Fact]
    public async Task Scalar_and_export_are_absent_in_production()
    {
        await using var production = StoreHost.Create(["--environment", "Production",
            "--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"],
            services => services.AddDataProtection().UseEphemeralDataProtectionProvider());
        await production.StartAsync();
        using var http = new HttpClient { BaseAddress = new Uri(production.Urls.Single()) };
        foreach (var path in new[] { "/scalar/", "/openapi/v1.json" })
        {
            using var response = await http.GetAsync(path);
            Assert.Equal(404, (int)response.StatusCode);
        }
    }
}
