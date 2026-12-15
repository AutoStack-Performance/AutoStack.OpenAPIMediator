using Microsoft.OpenApi;
using Xunit;

namespace AutoStack.OpenAPIMediator.Core.Tests;

public sealed class StoreContractTests
{
    [Fact]
    public void StoreContract_parses_without_errors()
    {
        var path = Path.GetFullPath("../../../../../samples/contracts/store.openapi.yaml", AppContext.BaseDirectory);
        var result = ContractParser.Parse(File.ReadAllText(path), path);
        Assert.Empty(result.Diagnostic!.Errors);
        var document = Assert.IsType<OpenApiDocument>(result.Document);
        Assert.Equal("Store", document.Info.Title);
        Assert.Contains("inventoryAdjusted", document.Webhooks!.Keys);
        Assert.Contains("OrderNotification", document.Components!.Callbacks!.Keys);
        Assert.Contains("XmlEnvelope", document.Components.Schemas!.Keys);
    }

    [Theory]
    [InlineData("api.json")]
    [InlineData("api.yaml")]
    public void Boolean_property_schemas_preserve_their_meaning_without_modifying_examples(string file)
    {
        const string spec = """
            {"openapi":"3.1.2","info":{"title":"Booleans","version":"1"},"paths":{},
             "components":{"schemas":{"Record":{"type":"object","properties":{"any":true,"never":false},
             "examples":[{"properties":{"any":true,"never":false}}]}}}}
            """;
        var read = ContractParser.Parse(spec, file);
        Assert.Empty(read.Diagnostic!.Errors);
        var record = read.Document!.Components!.Schemas!["Record"];
        Assert.Null(record.Properties!["any"].Type);
        Assert.NotNull(record.Properties["never"].Not);
        Assert.True(record.Examples![0]!["properties"]!["any"]!.GetValue<bool>());
        Assert.False(record.Examples[0]!["properties"]!["never"]!.GetValue<bool>());
    }
}
