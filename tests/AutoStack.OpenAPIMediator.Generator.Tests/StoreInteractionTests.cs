using System.Text.Json.Nodes;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    [Theory]
    [InlineData("allOf")]
    [InlineData("property")]
    [InlineData("array")]
    [InlineData("map")]
    [InlineData("oneOf")]
    public void Constraint_cannot_disappear_inside_a_composed_model(string location)
    {
        var unsupported = new JsonObject
        {
            ["type"] = "object",
            ["propertyNames"] = Store.Value["components"]!["schemas"]!["PartnerManifest"]!["propertyNames"]!.DeepClone()
        };
        var operation = Probe();
        var schema = location switch
        {
            "allOf" => new JsonObject { ["allOf"] = new JsonArray(unsupported) },
            "array" => new JsonObject { ["type"] = "array", ["items"] = unsupported },
            "map" => new JsonObject { ["type"] = "object", ["additionalProperties"] = unsupported },
            "property" => new JsonObject { ["type"] = "object", ["properties"] = new JsonObject { ["child"] = unsupported } },
            _ => new JsonObject { ["oneOf"] = new JsonArray(unsupported, new JsonObject { ["type"] = "integer" }) }
        };
        operation["requestBody"] = new JsonObject
        {
            ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = schema } }
        };
        var result = CompileProbe(operation);
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, file => file.SourceText.ToString().Contains("JsonSchema.FromText("));
    }

    [Theory]
    [InlineData(0, "Partner", "Certificate")]
    [InlineData(1, "Directory", "orders")]
    [InlineData(2, "Basic", null)]
    [InlineData(3, "Bearer", null)]
    [InlineData(4, "PartnerKey", "Session")]
    public void Requirements_preserve_conjunctions_and_scopes(int index, string scheme, string? second)
    {
        var operation = Probe();
        operation["security"] = new JsonArray(Upload["security"]![index]!.DeepClone());
        var native = CompileProbe(operation);
        Assert.Empty(native.Diagnostics);
        Assert.Contains(native.GeneratedSources, file => file.SourceText.ToString().Contains("AddAuthenticationSchemes("));
        operation["x-openapi-mediator"] = JsonNode.Parse("""{"authorization":{"policy":"Partner.Read"}}""");
        var compiled = CompileProbe(operation);
        Assert.Empty(compiled.Diagnostics);
        var endpoint = compiled.GeneratedSources.Single(f => f.HintName.Contains("ProbeCommandEndpoint")).SourceText.ToString();
        Assert.Contains("\"Partner.Read\"", endpoint);
        Assert.Contains("RequireOpenApiSecurity(", endpoint);
        Assert.Contains("\"" + scheme + "\"", endpoint);
        if (second != null) Assert.Contains("\"" + second + "\"", endpoint);
        if (index == 0) Assert.Contains("\"manage\"", endpoint);
    }

    [Fact]
    public void Callback_metadata_does_not_create_an_inbound_route()
    {
        var operation = Probe();
        operation["callbacks"] = Upload["callbacks"]!.DeepClone();
        var result = CompileProbe(operation);
        Assert.Empty(result.Diagnostics);
        var endpoint = Assert.Single(result.GeneratedSources, f => f.HintName.Contains("Endpoint.g.cs"));
        Assert.Contains("\"onStatus\"", endpoint.SourceText.ToString());
        Assert.DoesNotContain(result.GeneratedSources, f => f.HintName.Contains("ReceiveNotification"));
    }
}
