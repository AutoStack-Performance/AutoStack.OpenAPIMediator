using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    [Theory]
    [InlineData("./refs/node.json#child", null)]
    [InlineData("./refs/node.json#missing", "OAM210")]
    [InlineData("./refs/missing.json#child", "OAM004")]
    [InlineData("https://invalid.example/node#child", "OAM004")]
    public void Dynamic_target_must_be_declared(string target, string? diagnostic)
    {
        var input = new File($$"""
            openapi: 3.1.0
            info: { title: Inventory, version: "1" }
            paths:
              /tree:
                post:
                  operationId: SubmitTree
                  security: []
                  requestBody:
                    required: true
                    content:
                      application/json:
                        schema:
                          type: object
                          properties:
                            root: { $dynamicRef: '{{target}}' }
                  responses: { '204': { description: Saved } }
            """);
        var resource = new File("""{"$dynamicAnchor":"child","type":"integer"}""", "refs/node.json");
        var result = Driver("Models,Commands,Endpoints", input, resource).GetRunResult();
        if (diagnostic == null)
        {
            Assert.Empty(result.Diagnostics);
            Assert.Contains(result.GeneratedTrees, t => t.ToString().Contains("JsonSchema.FromText"));
        }
        else Assert.Contains(result.Diagnostics, d => d.Id == diagnostic);
    }
}
