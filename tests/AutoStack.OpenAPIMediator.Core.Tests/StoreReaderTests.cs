using Microsoft.OpenApi;
using Xunit;

namespace AutoStack.OpenAPIMediator.Core.Tests;

public sealed class StoreReaderTests
{
    private static OpenApiDocument Read(string file)
    {
        var path = Path.GetFullPath("../../../../../samples/contracts/" + file, AppContext.BaseDirectory);
        var read = ContractParser.Parse(File.ReadAllText(path), path);
        Assert.Empty(read.Diagnostic!.Errors);
        return Assert.IsType<OpenApiDocument>(read.Document);
    }

    private static readonly Lazy<OpenApiDocument> Store = new(() => Read("store.openapi.yaml"));
    private static OpenApiComponents Components => Store.Value.Components!;
    private static OpenApiOperation Partner =>
        Store.Value.Paths["/partners/{segment}/{area}"].Operations![HttpMethod.Post];

    [Theory]
    [InlineData("StoreRole", SecuritySchemeType.ApiKey, "X-Store-Role", "Header")]
    [InlineData("Session", SecuritySchemeType.ApiKey, "session", "Cookie")]
    [InlineData("PartnerKey", SecuritySchemeType.ApiKey, "partnerKey", "Query")]
    [InlineData("Basic", SecuritySchemeType.Http, "basic", null)]
    [InlineData("Bearer", SecuritySchemeType.Http, "bearer", "JWT")]
    [InlineData("Partner", SecuritySchemeType.OAuth2, null, null)]
    [InlineData("Certificate", SecuritySchemeType.MutualTLS, null, null)]
    [InlineData("Directory", SecuritySchemeType.OpenIdConnect, null, "https://identity.example.org/.well-known/openid-configuration")]
    public void Security_scheme(string key, SecuritySchemeType type, string? name, string? detail)
    {
        var scheme = Components.SecuritySchemes![key];
        Assert.Equal(type, scheme.Type);
        Assert.Equal(name, scheme.Name ?? scheme.Scheme);
        Assert.Equal(detail, scheme.In?.ToString() ?? scheme.BearerFormat ?? scheme.OpenIdConnectUrl?.ToString());
    }

    [Theory]
    [InlineData("implicit", true, false)]
    [InlineData("password", false, true)]
    [InlineData("clientCredentials", false, true)]
    [InlineData("authorizationCode", true, true)]
    public void OAuth_flow(string name, bool authorize, bool token)
    {
        var flows = Components.SecuritySchemes!["Partner"].Flows!;
        var flow = name switch
        {
            "implicit" => flows.Implicit!,
            "password" => flows.Password!,
            "clientCredentials" => flows.ClientCredentials!,
            _ => flows.AuthorizationCode!
        };
        Assert.Equal(authorize ? "/authorize" : null, flow.AuthorizationUrl?.AbsolutePath);
        Assert.Equal(token ? "/token" : null, flow.TokenUrl?.AbsolutePath);
        Assert.Equal("/refresh", flow.RefreshUrl!.AbsolutePath);
        Assert.Equal("Read orders", flow.Scopes!["orders"]);
        Assert.Equal(name == "authorizationCode", flow.Scopes.ContainsKey("manage"));
    }

    [Theory]
    [InlineData("schemas", "PartnerManifest")]
    [InlineData("securitySchemes", "AlternateStoreRole")]
    [InlineData("examples", "RemoteOrder")]
    [InlineData("links", "OrderById")]
    [InlineData("callbacks", "OrderNotification")]
    [InlineData("headers", "ETag")]
    [InlineData("pathItems", "InventoryEvent")]
    [InlineData("parameters", "OrderId")]
    [InlineData("responses", "Orders")]
    [InlineData("requestBodies", "OrderInput")]
    public void Component_category(string category, string name)
    {
        IEnumerable<string> keys = category switch
        {
            "schemas" => Components.Schemas!.Keys,
            "securitySchemes" => Components.SecuritySchemes!.Keys,
            "examples" => Components.Examples!.Keys,
            "links" => Components.Links!.Keys,
            "callbacks" => Components.Callbacks!.Keys,
            "headers" => Components.Headers!.Keys,
            "pathItems" => Components.PathItems!.Keys,
            "parameters" => Components.Parameters!.Keys,
            "responses" => Components.Responses!.Keys,
            "requestBodies" => Components.RequestBodies!.Keys,
            _ => throw new ArgumentOutOfRangeException(nameof(category))
        };
        Assert.Contains(name, keys);
    }

    [Theory]
    [InlineData("request.example", "pen")]
    [InlineData("request.reference", "EX-001")]
    [InlineData("request.external", "https://example.org/fixtures/order.json")]
    [InlineData("response.link", "GetOrder")]
    [InlineData("link.server", "https://east.example.org/api/v1")]
    [InlineData("link.parameters", "$response.body#/id")]
    [InlineData("link.requestBody", "$request.body")]
    [InlineData("link.operationRef", "#/paths/~1partners~1%7Bsegment%7D~1%7Barea%7D/post")]
    [InlineData("parameter.content", "4")]
    [InlineData("parameter.examples", "example")]
    [InlineData("header.examples", "TRACK")]
    [InlineData("header.content", "Object")]
    [InlineData("header.example", "\"v1\"")]
    [InlineData("header.style", "Simple")]
    [InlineData("header.explode", "False")]
    [InlineData("header.deprecated", "False")]
    [InlineData("reference.summary", "An order")]
    [InlineData("reference.description", "Latest order details")]
    [InlineData("callback.url", "{$request.body#/notifyUrl}")]
    [InlineData("callback.operation", "ReceiveNotification")]
    [InlineData("webhook.operation", "InventoryAdjusted")]
    [InlineData("encoding.contentType", "application/pdf")]
    [InlineData("encoding.headers", "Integer")]
    [InlineData("encoding.style", "Form")]
    [InlineData("encoding.explode", "True")]
    [InlineData("encoding.allowReserved", "True")]
    public void Document_relationship(string feature, string expected)
    {
        var content = Partner.RequestBody!.Content!;
        var part = content["multipart/form-data"].Encoding!["document"];
        var form = content["application/x-www-form-urlencoded"].Encoding!["codes"];
        var success = Partner.Responses!["2XX"];
        var retry = success.Links!["retry"];
        var callback = Assert.Single(Partner.Callbacks!["onStatus"].PathItems!);
        var paths = Store.Value.Paths;
        var create = paths["/orders"].Operations![HttpMethod.Post];
        var examples = create.RequestBody!.Content!["application/json"].Examples!;
        var header = create.Responses!["201"].Headers!["ETag"];
        var response = Assert.IsType<OpenApiResponseReference>(paths["/orders/{orderId}"].Operations![HttpMethod.Get].Responses!["200"]);
        var link = create.Responses["201"].Links!["follow"];
        var actual = feature switch
        {
            "request.example" => paths["/checks"].Operations![HttpMethod.Post].RequestBody!.Content!.Single().Value.Example!["sku"]!.ToString(),
            "request.reference" => examples["small"].Value!["reference"]!.ToString(),
            "request.external" => examples["remote"].ExternalValue,
            "response.link" => link.OperationId,
            "link.server" => link.Server!.Url,
            "link.parameters" => link.Parameters!["orderId"].Expression!.ToString(),
            "link.requestBody" => retry.RequestBody!.Expression!.ToString(),
            "link.operationRef" => retry.OperationRef,
            "parameter.content" => Partner.Parameters![5].Content!["application/json"].Example!["x"]!.ToString(),
            "parameter.examples" => Partner.Parameters![0].Examples!["direct"].Value!.ToString(),
            "header.examples" => success.Headers!["X-Tracking"].Examples!["sample"].Value!.ToString(),
            "header.content" => success.Headers!["X-Data"].Content!["application/json"].Schema!.Type.ToString(),
            "header.example" => header.Example!.ToString(),
            "header.style" => header.Style.ToString(),
            "header.explode" => header.Explode.ToString(),
            "header.deprecated" => header.Deprecated.ToString(),
            "reference.summary" => response.Reference.Summary,
            "reference.description" => response.Reference.Description,
            "callback.url" => callback.Key.ToString(),
            "callback.operation" => callback.Value.Operations![HttpMethod.Post].OperationId,
            "webhook.operation" => Store.Value.Webhooks!["inventoryAdjusted"].Operations![HttpMethod.Post].OperationId,
            "encoding.contentType" => part.ContentType,
            "encoding.headers" => part.Headers!["X-Part-Id"].Schema!.Type.ToString(),
            "encoding.style" => form.Style.ToString(),
            "encoding.explode" => form.Explode.ToString(),
            "encoding.allowReserved" => form.AllowReserved.ToString(),
            _ => throw new ArgumentOutOfRangeException(nameof(feature))
        };
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Alternate_license_and_path_reference()
    {
        var variant = Read("store.variants.yaml");
        Assert.Equal("https://example.org/terms", variant.Info.License!.Url!.ToString());
        var operation = Assert.Single(OperationContext.Enumerate(variant));
        Assert.Equal("Exchange", operation.Operation.OperationId);
        Assert.Contains(operation.GetEffectiveParameters(), p => p.Name == "id" && p.Required);
    }
}
