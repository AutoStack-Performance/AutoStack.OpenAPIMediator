using Microsoft.AspNetCore.Routing;
using Store;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Fact]
    public void Effective_requirements_keep_inherited_roles_and_scopes()
    {
        var data = ByName("CheckWarehouse").Metadata.GetMetadata<global::AutoStack.OpenAPIMediator.Generated.SecurityMetadata>()!;
        Assert.False(data.Optional);
        Assert.Equal("writer", Assert.Single(data.Roles));
        var requirement = Assert.Single(Assert.Single(data.Alternatives));
        Assert.True(requirement.UsesScopes);
        Assert.Equal("inventory", Assert.Single(requirement.Values));
        Assert.Equal("Shop", requirement.Scheme);
        var either = ByName("CheckEither").Metadata.GetMetadata<global::AutoStack.OpenAPIMediator.Generated.SecurityMetadata>()!;
        Assert.Equal(2, either.Alternatives.Length);
    }

    [Fact]
    public void User_cache_is_configured_only_on_the_annotated_query()
    {
        Assert.Equal(30, ByName("GetOrder").Metadata.GetMetadata<StoreEndpointRegistration.UserCache>()?.Seconds);
        Assert.Null(ByName("CheckWarehouse").Metadata.GetMetadata<StoreEndpointRegistration.UserCache>());
    }

    private RouteEndpoint ByName(string name) => Routes.Single(e =>
        e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == name);

    [Theory]
    [InlineData("info.title", "Store")]
    [InlineData("info.summary", "Order processing and contract examples")]
    [InlineData("info.description", "The live **Store** endpoints use the development role header.")]
    [InlineData("info.version", "1.0.0")]
    [InlineData("info.termsOfService", "https://example.org/store/terms")]
    [InlineData("contact.name", "Store team")]
    [InlineData("contact.url", "https://example.org/store/contact")]
    [InlineData("contact.email", "store@example.org")]
    [InlineData("license.name", "Example contract")]
    [InlineData("license.identifier", "LicenseRef-Example")]
    [InlineData("root.jsonSchemaDialect", "https://spec.openapis.org/oas/3.1/dialect/base")]
    [InlineData("docs.description", "Store user guide")]
    [InlineData("docs.url", "https://example.org/store")]
    [InlineData("tag.description", "Sales orders")]
    [InlineData("tag.externalDocs", "https://example.org/store/orders")]
    [InlineData("server.url", "https://{region}.example.org:{port}/api/v1")]
    [InlineData("server.description", "Example regional deployment")]
    [InlineData("variable.default", "east")]
    [InlineData("variable.enum", "east,west")]
    [InlineData("variable.description", "Regional host")]
    [InlineData("webhooks", "inventoryAdjusted")]
    public void Generated_contract_metadata(string feature, string expected)
    {
        var doc = ByName("CreateOrder").Metadata.GetMetadata<StoreEndpointRegistration.Contract>()!;
        var tag = doc.Tags.Single(t => t.Name == "Orders");
        var region = doc.Servers[1].Variables.Single(v => v.Name == "region");
        var actual = feature switch
        {
            "info.title" => doc.Title,
            "info.summary" => doc.Summary,
            "info.description" => doc.Description?.Split('\n')[0],
            "info.version" => doc.Version,
            "info.termsOfService" => doc.TermsOfService,
            "contact.name" => doc.Contact?.Name,
            "contact.url" => doc.Contact?.Url,
            "contact.email" => doc.Contact?.Email,
            "license.name" => doc.License?.Name,
            "license.identifier" => doc.License?.Identifier,
            "root.jsonSchemaDialect" => doc.Dialect,
            "docs.description" => doc.Documentation?.Description,
            "docs.url" => doc.Documentation?.Url,
            "tag.description" => tag.Description,
            "tag.externalDocs" => tag.Documentation?.Url,
            "server.url" => doc.Servers[1].Url,
            "server.description" => doc.Servers[1].Description,
            "variable.default" => region.Default,
            "variable.enum" => string.Join(",", region.Values),
            "variable.description" => region.Description,
            "webhooks" => Assert.Single(doc.Webhooks),
            _ => throw new ArgumentOutOfRangeException(nameof(feature))
        };
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("ListOrders", "summary", "Order collection")]
    [InlineData("ListOrders", "description", "Create and find orders")]
    [InlineData("ListOrders", "externalDocs", "https://example.org/store/filter")]
    [InlineData("ListOrders", "parameterDescription", "Zero-based offset")]
    [InlineData("ListOrders", "deprecated", "True")]
    [InlineData("ListOrders", "explode", "True")]
    [InlineData("ListOrders", "server", "/api/v1")]
    [InlineData("GetOrder", "style", "Simple")]
    [InlineData("GetOrder", "required", "True")]
    [InlineData("GetOrder", "security", "StoreRole")]
    [InlineData("GetHealth", "cleared", "0")]
    [InlineData("CreateOrder", "method", "POST")]
    [InlineData("CreateOrder", "body", "Order creation or replacement payload")]
    [InlineData("CreateOrder", "examples", "remote,small")]
    [InlineData("CreateOrder", "link", "GetOrder")]
    [InlineData("CreateOrder", "status", "201")]
    [InlineData("CreateOrder", "path", "/orders")]
    public void Generated_operation_metadata(string name, string feature, string expected)
    {
        var op = ByName(name).Metadata.GetMetadata<StoreEndpointRegistration.Operation>()!;
        Assert.Equal(name, op.Id);
        var actual = feature switch
        {
            "summary" => op.PathSummary,
            "description" => op.PathDescription,
            "externalDocs" => op.Documentation?.Url,
            "parameterDescription" => op.Parameters.Single(p => p.Name == "cursor").Description,
            "deprecated" => op.Parameters.Single(p => p.Name == "cursor").Deprecated.ToString(),
            "explode" => op.Parameters.Single(p => p.Name == "tags").Explode.ToString(),
            "server" => Assert.Single(op.Servers).Url,
            "style" => Assert.Single(op.Parameters).Style,
            "required" => Assert.Single(op.Parameters).Required.ToString(),
            "security" => Assert.Single(Assert.Single(op.Security)).Scheme,
            "cleared" => op.Security.Count.ToString(),
            "method" => op.Method,
            "body" => op.BodyDescription,
            "examples" => string.Join(",", op.BodyExamples),
            "link" => Assert.Single(op.Links).OperationId,
            "status" => Assert.Single(op.Links).Status,
            "path" => op.Path,
            _ => throw new ArgumentOutOfRangeException(nameof(feature))
        };
        Assert.Equal(expected, actual);
    }
}
