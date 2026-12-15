using System.Text.Json.Nodes;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    [Theory]
    [InlineData("3.0.3")]
    [InlineData("3.1.2")]
    [InlineData("3.2.0")]
    public void Static_export_is_a_native_safe_opt_in(string version)
    {
        var spec = Spec.Replace("3.1.0", version);
        Assert.DoesNotContain(Generate(spec).GeneratedSources, s => s.HintName.EndsWith("StaticOpenApi.g.cs"));
        Reject(Generate(spec, "StaticOpenApi"), "OAM008");
        var result = Generate(spec, "Endpoints;StaticOpenApi");
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("StaticOpenApi.g.cs")).SourceText.ToString();
        Assert.Contains("MapShopOpenApi", source);
        Assert.Contains(version, source);
        Assert.Contains("ListItems", source);
        Assert.DoesNotContain("Microsoft.OpenApi", source);
        Assert.DoesNotContain("JsonSerializer", source);
    }

    [Theory]
    [InlineData("/files/form", "StoreAttachmentsForm", "OpenReadStream")]
    [InlineData("/files/hash", "HashFileCommand", "global::System.IO.Stream")]
    [InlineData("/exports/{id}", "DownloadQuery", "global::System.IO.Stream")]
    [InlineData("/labels", "ReadLabelInput", "ReadLabelApplicationJsonInput")]
    [InlineData("/representations", "SelectRepresentationResult", "StatusCode")]
    public void Transport_types_do_not_escape_the_host(string path, string hint, string expected)
    {
        var operation = Store.Value["paths"]![path]!.AsObject().First().Value!.DeepClone().AsObject();
        operation["security"] = new JsonArray();
        var result = CompileProbe(operation, path, Store.Value["paths"]![path]!.AsObject().First().Key);
        Assert.Empty(result.Diagnostics);
        var model = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("." + hint + ".g.cs")).SourceText.ToString();
        Assert.Contains(expected, model);
        Assert.DoesNotContain("Microsoft.AspNetCore", model);
    }

    [Theory]
    [InlineData("oneOf")]
    [InlineData("anyOf")]
    public void Same_token_alternatives_have_independent_typed_matches(string keyword)
    {
        var operation = Probe();
        operation["requestBody"] = JsonNode.Parse($$$"""
            {"required":true,"content":{"application/json":{"schema":{
                "{{{keyword}}}":[{"type":"number","minimum":5},{"type":"number","multipleOf":2}]
            }
            }
            }
            }
            """);
        var result = CompileProbe(operation);
        Assert.Empty(result.Diagnostics);
        var model = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith(".ProbeRequest.g.cs")).SourceText.ToString();
        Assert.Contains("double? Case1", model);
        Assert.Contains("double? Case2", model);
        Assert.DoesNotContain("Json.Schema", model);
    }

    [Fact]
    public void Conditional_streams_choose_the_envelope_only_when_needed()
    {
        var result = Generate(Sample("store32.openapi.yaml"));
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
        string Find(string suffix) => Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("." + suffix + ".g.cs")).SourceText.ToString();
        Assert.Contains("IStreamCommand<", Find("RelayEntriesCommand"));
        Assert.Contains("IQuery<", Find("GetDeliveryQuery"));
        Assert.Contains("IAsyncEnumerable<", Find("GetDeliveryResult"));
        Assert.Contains("int XVersion", Find("GetDeliveryResult"));
        Assert.Contains("CreateStream", Find("RelayEntriesCommandEndpoint"));
        Assert.Contains("http.Abort()", Find("RelayEntriesCommandEndpoint"));
    }
}
