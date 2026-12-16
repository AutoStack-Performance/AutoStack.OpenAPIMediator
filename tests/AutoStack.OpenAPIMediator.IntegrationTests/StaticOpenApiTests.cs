using System.Text.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Fact]
    public async Task Static_documents_describe_every_mapped_operation_once()
    {
        var actual = new HashSet<string>();
        foreach (var (name, version) in new[] { ("Store", "3.1"), ("Exchange", "3.2"), ("Warehouse", "3.0"), ("Catalog", "3.1") })
        {
            using var response = await client.GetAsync($"/openapi/{name}.json");
            response.EnsureSuccessStatusCode();
            Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
            var root = document.RootElement;
            Assert.StartsWith(version + ".", root.GetProperty("openapi").GetString());
            var paths = root.GetProperty("paths");
            foreach (var path in paths.EnumerateObject())
            foreach (var method in path.Value.EnumerateObject())
            {
                if (method.Name == "additionalOperations")
                {
                    foreach (var custom in method.Value.EnumerateObject())
                        Assert.True(actual.Add(custom.Name + " " + path.Name));
                }
                else if (method.Value.ValueKind == JsonValueKind.Object && method.Value.TryGetProperty("responses", out _))
                    Assert.True(actual.Add(method.Name.ToUpperInvariant() + " " + path.Name));
            }
            if (name == "Exchange")
                Assert.Equal("#/components/securitySchemes/Shop", root.GetProperty("components").GetProperty("securitySchemes")
                    .GetProperty("ShopAlias").GetProperty("$ref").GetString());
            if (name == "Catalog")
                Assert.Contains(root.GetProperty("components").GetProperty("schemas").EnumerateObject(),
                    item => item.Value.TryGetProperty("$id", out var id) && id.GetString() == "https://example.org/store/base-tree");
        }
        var mapped = Routes.Where(r => r.Metadata.GetMetadata<IExcludeFromDescriptionMetadata>()?.ExcludeFromDescription != true)
            .SelectMany(r => r.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Select(m =>
                m + " " + r.RoutePattern.RawText!.Replace(":guid}", "}", StringComparison.Ordinal)));
        Assert.Equal(mapped.Order(), actual.Order());
    }
}
