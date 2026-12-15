using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Microsoft.OpenApi.YamlReader;
using SharpYaml.Serialization;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    private static string Sample(string name = "store.openapi.yaml") =>
        System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "../../../../../samples/contracts", name));

    private static readonly Lazy<JsonObject> Store = new(() =>
    {
        var yaml = new YamlStream();
        using var reader = new StringReader(Sample());
        yaml.Load(reader);
        return YamlConverter.ToJsonNode(yaml.Documents.Single())!.AsObject();
    });

    private static JsonNode Partner => Store.Value["paths"]!["/partners/{segment}/{area}"]!;
    private static JsonNode Upload => Partner["post"]!;

    private static JsonObject Probe() => JsonNode.Parse("""
        {"operationId":"Probe","security":[],"responses":{"204":{"description":"ok"}}}
        """)!.AsObject();

    private static GeneratorRunResult CompileProbe(JsonObject operation, string path = "/probe", string verb = "post")
    {
        var root = JsonNode.Parse("""
            {"openapi":"3.1.2","info":{"title":"Store","version":"1"},"paths":{}}
            """)!;
        root["paths"]![path] = new JsonObject { [verb] = operation.DeepClone() };
        root["components"] = Store.Value["components"]!.DeepClone();
        var result = Driver("Models,Commands,Queries,Endpoints", new File(root.ToJsonString(), "probe.json"))
            .GetRunResult().Results.Single();
        Assert.Null(result.Exception);
        return result;
    }

    private static void Reject(GeneratorRunResult result, string code)
    {
        var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == code);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.True(diagnostic.Location.GetLineSpan().IsValid);
        Assert.Empty(result.GeneratedSources);
    }

    [Theory]
    [InlineData("matrix", 0)]
    [InlineData("label", 1)]
    [InlineData("cookie", 0)]
    [InlineData("allowEmptyValue", 1)]
    [InlineData("allowReserved", 1)]
    [InlineData("spaceDelimited", 2)]
    [InlineData("pipeDelimited", 3)]
    [InlineData("deepObject", 4)]
    [InlineData("content", 5)]
    public void Supported_binding(string feature, int index)
    {
        var path = feature is "matrix" or "label";
        var parameter = (path ? Partner : Upload)["parameters"]![index]!.DeepClone().AsObject();
        if (feature != "allowReserved") parameter.Remove("allowReserved");
        if (feature != "allowEmptyValue") parameter.Remove("allowEmptyValue");
        var operation = Probe();
        operation["parameters"] = new JsonArray(parameter);
        Assert.Empty(CompileProbe(operation, path ? "/probe/{" + parameter["name"] + "}" : "/probe").Diagnostics);
    }

    [Theory]
    [InlineData("application/octet-stream", "{}")]
    [InlineData("application/pdf", """{"schema":{"type":"string","format":"binary"}}""")]
    public void Binary_body_is_framework_independent(string media, string definition)
    {
        var operation = Probe();
        operation["requestBody"] = new JsonObject
        {
            ["content"] = new JsonObject { [media] = JsonNode.Parse(definition) }
        };
        var result = CompileProbe(operation);
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("global::System.IO.Stream? Input"));
    }

    [Theory]
    [InlineData("multipart/form-data")]
    [InlineData("application/xml")]
    [InlineData("application/x-www-form-urlencoded")]
    public void Supported_body(string media)
    {
        var operation = Probe();
        operation["requestBody"] = new JsonObject
        {
            ["content"] = new JsonObject { [media] = Upload["requestBody"]!["content"]![media]!.DeepClone() }
        };
        Assert.Empty(CompileProbe(operation).Diagnostics);
    }

    [Theory]
    [InlineData("1XX")]
    [InlineData("2XX")]
    [InlineData("3XX")]
    [InlineData("4XX")]
    [InlineData("5XX")]
    public void Status_range(string range)
    {
        var operation = Probe();
        operation["responses"]![range] = Upload["responses"]![range]!.DeepClone();
        var result = CompileProbe(operation);
        Assert.Empty(result.Diagnostics);
        if (range == "2XX") Assert.Contains(result.GeneratedSources, f => f.SourceText.ToString().Contains("int StatusCode"));
    }

    [Theory]
    [InlineData("content", "application/*")]
    [InlineData("content", "*/*")]
    [InlineData("headers", "X-Data")]
    public void Response_representation(string field, string name)
    {
        var operation = Probe();
        operation["responses"]!["200"] = new JsonObject
        {
            ["description"] = "OK",
            [field] = new JsonObject { [name] = Upload["responses"]!["2XX"]![field]![name]!.DeepClone() }
        };
        Assert.Empty(CompileProbe(operation).Diagnostics);
    }

    [Theory]
    [InlineData("parameters/OrderId")]
    [InlineData("headers/ETag")]
    [InlineData("schemas/Order")]
    [InlineData("securitySchemes/StoreRole")]
    [InlineData("callbacks/OrderNotification")]
    [InlineData("examples/OrderExample")]
    [InlineData("links/OrderById")]
    [InlineData("requestBodies/OrderInput")]
    [InlineData("responses/Orders")]
    [InlineData("pathItems/InventoryEvent")]
    public void No_external_loading_for_any_reference_kind(string reference)
    {
        var raw = Sample();
        var fragment = "#/components/" + reference + "'";
        Assert.Contains(fragment, raw);
        Reject(Generate(raw.Replace(fragment, "external.yaml" + fragment)), "OAM004");
    }

    [Fact]
    public void External_document() => Reject(Generate(Sample("store.variants.yaml")), "OAM004");

    [Theory]
    [InlineData("get", "OAM105")]
    [InlineData("head", "OAM105")]
    public void Body_on_read(string method, string code)
    {
        var operation = Probe();
        operation["requestBody"] = Store.Value["paths"]!["/checks"]!["post"]!["requestBody"]!.DeepClone();
        Reject(CompileProbe(operation, verb: method), code);
    }

    [Fact]
    public void Head_response_has_no_body()
    {
        var operation = Probe();
        operation["responses"] = Store.Value["paths"]!["/checks"]!["post"]!["responses"]!.DeepClone();
        Reject(CompileProbe(operation, verb: "head"), "OAM106");
    }

    [Theory]
    [InlineData("PartnerUpload")]
    [InlineData("InspectGateway")]
    public void Opt_out_is_local_to_operation(string operationId)
    {
        var result = Generate(Sample());
        var exclusion = Assert.Single(result.Diagnostics,
            d => d.Id == "OAM113" && d.Location.SourceSpan.Start == Sample().IndexOf(operationId, StringComparison.Ordinal));
        Assert.Equal(DiagnosticSeverity.Info, exclusion.Severity);
        Assert.DoesNotContain(result.GeneratedSources, s => s.HintName.Contains(operationId));
        Assert.Contains(result.GeneratedSources, s => s.HintName.Contains("ValidateProductCommand"));
    }

    [Theory]
    [InlineData("3.0.3")]
    [InlineData("3.1.2")]
    [InlineData("3.2.0")]
    public void Trace(string version)
    {
        var trace = Store.Value["paths"]!["/examples/diagnostics"]!["trace"]!.DeepClone().AsObject();
        trace.Remove("x-openapi-mediator");
        trace["security"] = new JsonArray();
        var result = Generate(Spec.Replace("3.1.0", version).Replace("get:", "trace:")
            .Replace("operationId: ListItems", "operationId: " + trace["operationId"]!.GetValue<string>()));
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("InspectGatewayQuery"));
    }

    [Theory]
    [InlineData("patternProperties")]
    [InlineData("propertyNames")]
    [InlineData("dependentRequired")]
    [InlineData("dependentSchemas")]
    [InlineData("if")]
    [InlineData("then")]
    [InlineData("else")]
    [InlineData("not")]
    [InlineData("unevaluatedProperties")]
    [InlineData("contains", "labels")]
    [InlineData("minContains", "labels")]
    [InlineData("maxContains", "labels")]
    [InlineData("prefixItems", "location")]
    [InlineData("unevaluatedItems", "location")]
    [InlineData("$dynamicRef", "child")]
    public void Json_schema_keyword(string keyword, string? property = null)
    {
        var manifest = Store.Value["components"]!["schemas"]!["PartnerManifest"]!;
        var source = property == null ? manifest : manifest["properties"]![property]!;
        var operation = Probe();
        var schema = new JsonObject { ["type"] = source["type"]?.DeepClone() ?? "object",
            [keyword] = source[keyword]!.DeepClone() };
        if (schema["type"]!.ToString() == "array") schema["items"] = new JsonObject { ["type"] = "string" };
        operation["requestBody"] = new JsonObject
        {
            ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = schema } }
        };
        var result = CompileProbe(operation);
        if (keyword == "$dynamicRef") Reject(result, "OAM210");
        else
        {
            Assert.Empty(result.Diagnostics);
            Assert.Contains(result.GeneratedSources, file => file.SourceText.ToString().Contains("JsonSchema.FromText("));
        }
    }

    [Theory]
    [InlineData("matrixpathCompactString", false)]
    [InlineData("matrixpathCompactArray", false)]
    [InlineData("matrixpathCompactObject", false)]
    [InlineData("matrixpathExplodedString", false)]
    [InlineData("matrixpathExplodedArray", false)]
    [InlineData("matrixpathExplodedObject", false)]
    [InlineData("labelpathCompactString", false)]
    [InlineData("labelpathCompactArray", false)]
    [InlineData("labelpathCompactObject", false)]
    [InlineData("labelpathExplodedString", false)]
    [InlineData("labelpathExplodedArray", false)]
    [InlineData("labelpathExplodedObject", false)]
    [InlineData("simpleheaderCompactString", true)]
    [InlineData("simpleheaderCompactArray", true)]
    [InlineData("simpleheaderCompactObject", false)]
    [InlineData("simpleheaderExplodedString", true)]
    [InlineData("simpleheaderExplodedArray", false)]
    [InlineData("simpleheaderExplodedObject", false)]
    [InlineData("simplepathCompactString", true)]
    [InlineData("simplepathCompactArray", false)]
    [InlineData("simplepathCompactObject", false)]
    [InlineData("simplepathExplodedString", true)]
    [InlineData("simplepathExplodedArray", false)]
    [InlineData("simplepathExplodedObject", false)]
    [InlineData("formqueryCompactString", true)]
    [InlineData("formqueryCompactArray", false)]
    [InlineData("formqueryCompactObject", false)]
    [InlineData("formqueryExplodedString", true)]
    [InlineData("formqueryExplodedArray", true)]
    [InlineData("formqueryExplodedObject", false)]
    [InlineData("spaceDelimitedqueryCompactArray", false)]
    [InlineData("spaceDelimitedqueryCompactObject", false)]
    [InlineData("pipeDelimitedqueryCompactArray", false)]
    [InlineData("pipeDelimitedqueryCompactObject", false)]
    [InlineData("deepObjectqueryExplodedObject", false)]
    public void Serialization_style(string component, bool supported)
    {
        var parameter = Store.Value["components"]!["parameters"]![component]!.DeepClone();
        var operation = Probe();
        operation["parameters"] = new JsonArray(parameter);
        var result = CompileProbe(operation, parameter["in"]!.ToString() == "path" ? "/probe/{item}" : "/probe");
        Assert.Empty(result.Diagnostics);
        if (!supported)
        {
            Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("node!.Deserialize"));
            return;
        }
        var attribute = parameter["in"]!.ToString() switch
        {
            "query" => "FromQuery", "header" => "FromHeader", _ => "FromRoute"
        };
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains(attribute));
    }

    [Theory]
    [InlineData("duration")]
    [InlineData("idn-email")]
    [InlineData("hostname")]
    [InlineData("idn-hostname")]
    [InlineData("ipv4")]
    [InlineData("ipv6")]
    [InlineData("iri")]
    [InlineData("iri-reference")]
    [InlineData("uri-template")]
    [InlineData("json-pointer")]
    [InlineData("relative-json-pointer")]
    [InlineData("regex")]
    public void Validated_format(string name)
    {
        var operation = Probe();
        var schema = Store.Value["components"]!["schemas"]!["FormatCatalog"]!["properties"]![name]!.DeepClone();
        operation["requestBody"] = new JsonObject
        {
            ["content"] = new JsonObject { ["application/json"] = new JsonObject { ["schema"] = schema } }
        };
        var result = CompileProbe(operation);
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("Invalid " + name));
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("string"));
    }
}
