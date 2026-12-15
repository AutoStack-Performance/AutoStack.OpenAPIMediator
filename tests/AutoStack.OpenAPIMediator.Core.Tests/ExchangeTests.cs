using Microsoft.OpenApi;
using Xunit;

namespace AutoStack.OpenAPIMediator.Core.Tests;

public sealed class ExchangeTests
{
    private static OpenApiDocument Read() => ContractParserTests.Valid(File.ReadAllText(Path.GetFullPath(
        "../../../../../samples/contracts/store32.openapi.yaml", AppContext.BaseDirectory)));

    [Theory]
    [InlineData("QUERY", "SearchCatalog")]
    [InlineData("REPORT", "ReportCatalog")]
    [InlineData("PURGE", "PurgeCatalog")]
    public void Operations(string verb, string id)
    {
        var doc = Read();
        var op = Assert.Single(OperationContext.Enumerate(doc), o => o.Operation.OperationId == id);
        Assert.Equal(verb, op.Method.Method);
        Assert.Equal("/catalog", op.Path);
    }

    [Fact]
    public void Media_references_and_fallback()
    {
        var doc = Read();
        var query = OperationContext.Enumerate(doc).Single(o => o.Operation.OperationId == "SearchCatalog");
        Assert.Equal("Filter", Assert.IsType<OpenApiSchemaReference>(query.Operation.RequestBody!.Content!["application/json"].Schema).Reference.Id);
        Assert.Equal("GeneralNotice", doc.Components!.Schemas!["Notice"].Discriminator!.DefaultMapping!.Reference.Id);
        Assert.Equal("Local", doc.Servers![0].Name);
    }
}
