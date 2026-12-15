using Microsoft.CodeAnalysis;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    [Theory]
    [InlineData("prefixItems:", "uniqueItems: true\n              prefixItems:")]
    [InlineData("              maxItems: 4\n              prefixItems:", "              maxItems: 1\n              prefixItems:")]
    [InlineData("parent: Exchange", "parent: Missing")]
    [InlineData("parent: Exchange", "parent: Catalog")]
    [InlineData("summary: Store exchange, kind: nav", "parent: Catalog, kind: nav")]
    [InlineData("defaultMapping: '#/components/schemas/GeneralNotice'", "defaultMapping: '#/components/schemas/Filter'")]
    [InlineData("    FilterJson:", "    NotFound:")]
    [InlineData("    FilterJson:", "    FilterJson: { $ref: 'other.yaml#/components/mediaTypes/Input' }\n    Unused:")]
    [InlineData("operationId: ReportCatalog", "operationId: SearchCatalog")]
    [InlineData("      REPORT:", "      BAD METHOD:")]
    [InlineData("      REPORT:", "      QUERY:")]
    [InlineData("operationId: ReadSelection\n      parameters:", "operationId: ReadSelection\n      parameters:\n        - { name: limit, in: query, schema: { type: integer } }")]
    [InlineData("operationId: ReadSelection\n      parameters:", "operationId: ReadSelection\n      parameters:\n        - { name: second, in: querystring, content: { application/json: { schema: { type: integer } } } }")]
    [InlineData("            prefixEncoding:\n              - contentType:", "            encoding: { x: { contentType: text/plain } }\n            prefixEncoding:\n              - contentType:")]
    [InlineData("application/vnd.store+json-seq: { itemSchema: { $ref: '#/components/schemas/Entry' } }", "application/vnd.store+json-seq: {}")]
    [InlineData("description: Catalog events", "description: Catalog events\n          headers: { Content-Length: { schema: { type: integer } } }")]
    [InlineData("itemSchema: { type: integer, format: int32, maximum: 10 }", "itemSchema: { type: string }")]
    public void Exchange_invalid_contract_produces_actionable_diagnostic(string before, string after)
    {
        var raw = Sample("store32.openapi.yaml").ReplaceLineEndings("\n");
        Assert.Contains(before, raw);
        var result = Generate(raw.Replace(before, after));
        Assert.Empty(result.GeneratedSources);
        Assert.Contains(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error &&
            d.Id.StartsWith("OAM", StringComparison.Ordinal) && d.Id != "OAM999");
    }

    [Theory]
    [InlineData("3.2.0")]
    [InlineData("3.2.1")]
    public void Exchange_json_documents_and_patch_versions(string version)
    {
        var json = """
            {
              "openapi":"VERSION", "security":[],
              "info":{"title":"Test","version":"1"},
              "paths":{"/check":{
                "query":{"operationId":"Echo","responses":{"200":{"summary":"Ok"}}},
                "additionalOperations":{"SEARCH":{"operationId":"Find","responses":{"204":{"description":"None"}}
                } }
              }}
            }
            """.Replace("VERSION", version);
        var run = Driver("Models,Commands,Queries,Endpoints", new File(json, "test.json")).GetRunResult().Results.Single();
        Assert.Null(run.Exception);
        Assert.Empty(run.Diagnostics);
        var text = string.Join("\n", run.GeneratedSources.Select(s => s.SourceText.ToString()));
        Assert.Contains("EchoQuery", text);
        Assert.Contains("FindCommand", text);
        Assert.Contains("\"SEARCH\"", text);
    }
}
