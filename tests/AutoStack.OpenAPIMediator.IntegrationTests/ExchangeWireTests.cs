using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Store.Exchange;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    private const string TicketXml = """<t:ticket xmlns:t="urn:store:ticket" id="3"><title>A &amp; B</title><note><![CDATA[<note>]]></note><label>x</label><label>y</label><values><n>1</n><n>2</n></values></t:ticket>""";

    [Fact]
    public async Task Exchange_xml_round_trip()
    {
        using var response = await Exchange("POST", "ticket", 200, content: new StringContent(TicketXml, Encoding.UTF8, "application/xml"));
        Assert.Equal("application/xml", response.Content.Headers.ContentType!.MediaType);
        var xml = XElement.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(XName.Get("ticket", "urn:store:ticket"), xml.Name);
        Assert.Equal("t", xml.GetPrefixOfNamespace(xml.Name.Namespace));
        Assert.Equal("3", xml.Attribute("id")!.Value);
        Assert.Equal("A & B", xml.Element("title")!.Value);
        Assert.Equal("<note>", Assert.Single(xml.Element("note")!.Nodes().OfType<XCData>()).Value);
        Assert.Equal(["x", "y"], xml.Elements("label").Select(e => e.Value));
        Assert.Equal(["1", "2"], xml.Element("values")!.Elements("n").Select(e => e.Value));
    }

    [Theory]
    [InlineData("urn:store:ticket", "urn:wrong")]
    [InlineData("id=\"3\"", "id=\"0\"")]
    [InlineData("id=\"3\"", "")]
    [InlineData("id=\"3\"", "id=\"x\"")]
    [InlineData("id=\"3\"", "id=\"3\" extra=\"x\"")]
    [InlineData("</title>", "</title><title>another</title>")]
    [InlineData("</title>", "</title><unknown/>")]
    [InlineData("<![CDATA[<note>]]>", "text")]
    [InlineData("<label>x</label><label>y</label>", "")]
    [InlineData("<label>x</label>", "<label/>")]
    [InlineData("<label>x</label>", "<label><child>x</child></label>")]
    [InlineData("<label>x</label>", "<label extra=\"1\">x</label>")]
    [InlineData("<values>", "<values>unexpected")]
    [InlineData("<values>", "<values extra=\"1\">")]
    [InlineData("<values>", "<values><other/>")]
    [InlineData("<t:ticket", "<!DOCTYPE ticket [<!ENTITY a 'expanded'>]><t:ticket")]
    [InlineData("</t:ticket>", "")]
    public async Task Exchange_bad_xml(string token, string replacement) =>
        await Exchange("POST", "ticket", 400, content: new StringContent(TicketXml.Replace(token, replacement), Encoding.UTF8, "application/xml"));

    [Theory]
    [InlineData("term=red+pen&tags=one&tags=two", 200)]
    [InlineData("term=ink&limit=4&limit=5", 400)]
    [InlineData("term=ink&tags=x&tags=x", 400)]
    [InlineData("term=ink&other=x", 400)]
    [InlineData("term=ink&limit=-1", 400)]
    [InlineData("term=x", 400)]
    public async Task Exchange_form(string raw, int status)
    {
        using var response = await Exchange("POST", "form", status,
            content: new StringContent(raw, Encoding.UTF8, "application/x-www-form-urlencoded"));
        if (status == 200)
        {
            var result = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("red pen", result.GetProperty("term").GetString());
            Assert.Equal("""["one","two"]""", result.GetProperty("tags").GetRawText());
        }
    }

    [Theory]
    [InlineData("ticket")]
    [InlineData("form")]
    public async Task Exchange_wrong_media_and_missing_body(string path)
    {
        await Exchange("POST", path, 415, "{}");
        await Exchange("POST", path, 400);
    }

    [Theory]
    [InlineData("self", "https://example.org/contracts/store32.openapi.yaml")]
    [InlineData("server", "Local")]
    [InlineData("parent", "Exchange")]
    [InlineData("kind", "nav")]
    [InlineData("summary", "Product catalog")]
    [InlineData("badge", "badge")]
    [InlineData("audience", "audience")]
    [InlineData("deprecated", "True")]
    [InlineData("oauth2MetadataUrl", "https://example.org/.well-known/oauth-authorization-server")]
    [InlineData("deviceAuthorizationUrl", "https://example.org/device")]
    [InlineData("tokenUrl", "https://example.org/token")]
    [InlineData("refreshUrl", "https://example.org/refresh")]
    [InlineData("scope", "Read inventory")]
    [InlineData("media", "FilterJson")]
    [InlineData("response", "Matching filters")]
    [InlineData("dataValue", """{"term":"red pen","tags":["a","b"]}""")]
    [InlineData("serializedValue", "term=red+pen&tags=a&tags=b")]
    [InlineData("reusable", """{"term":"pen"}""")]
    public void Exchange_documentation(string key, string expected)
    {
        var metadata = ByName("SearchCatalog").Metadata;
        var contract = metadata.GetMetadata<ExchangeEndpointRegistration.Contract>()!;
        var operation = metadata.GetMetadata<ExchangeEndpointRegistration.Operation>()!;
        var catalog = contract.Tags.Single(t => t.Name == "Catalog");
        var scheme = contract.Schemes.Single(s => s.Key == "Shop");
        var flow = scheme.DeviceAuthorization!;
        var example = ByName("ReadSelection").Metadata.GetMetadata<ExchangeEndpointRegistration.Operation>()!.Examples.Single(e => e.Source == "filter");
        var actual = key switch
        {
            "self" => contract.Self, "server" => Assert.Single(contract.Servers).Name,
            "parent" => catalog.Parent, "kind" => catalog.Kind, "summary" => catalog.Summary,
            "badge" => contract.Tags.Single(t => t.Name == "Live").Kind,
            "audience" => contract.Tags.Single(t => t.Name == "Internal").Kind,
            "deprecated" => contract.Schemes.Single(s => s.Key == "Legacy").Deprecated.ToString(),
            "oauth2MetadataUrl" => scheme.MetadataUrl, "deviceAuthorizationUrl" => flow.AuthorizationUrl,
            "tokenUrl" => flow.TokenUrl, "refreshUrl" => flow.RefreshUrl, "scope" => flow.Scopes["inventory"],
            "media" => Assert.Single(contract.MediaTypes),
            "response" => Assert.Single(operation.Responses).Summary,
            "dataValue" => example.DataValue, "serializedValue" => example.SerializedValue,
            "reusable" => operation.Examples.Single(e => e.Source == "request").SerializedValue,
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
        Assert.Equal(expected, actual);
    }
}
