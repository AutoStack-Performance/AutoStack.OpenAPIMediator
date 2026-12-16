using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Mvc;
using Store;
using Store.Models;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    [Theory]
    [InlineData("CheckPartner", "GET", "/access/partner")]
    [InlineData("CheckPartnerCertificate", "GET", "/access/partner-certificate")]
    [InlineData("InspectOrders", "HEAD", "/orders")]
    [InlineData("OrderMethods", "OPTIONS", "/orders")]
    [InlineData("ListOrders", "GET", "/orders")]
    [InlineData("CreateOrder", "POST", "/orders")]
    [InlineData("GetOrder", "GET", "/orders/{orderId}")]
    [InlineData("UpdateOrder", "PUT", "/orders/{orderId}")]
    [InlineData("DeleteOrder", "DELETE", "/orders/{orderId}")]
    [InlineData("ChangeOrderStatus", "PATCH", "/orders/{orderId}/status")]
    [InlineData("Orders_search", "POST", "/orders/search")]
    [InlineData("SubmitPayment", "POST", "/payments")]
    [InlineData("Submit", "POST", "/submissions")]
    [InlineData("GetSummary", "GET", "/summary")]
    [InlineData("GetHealth", "GET", "/health-information")]
    [InlineData("InspectStock", "GET", "/checks/{zone}")]
    [InlineData("ReplaceRemark", "PUT", "/checks/remark")]
    [InlineData("CheckContact", "POST", "/checks/contact")]
    [InlineData("ValidateProduct", "POST", "/checks")]
    public void Registration_matches_contract(string id, string method, string path)
    {
        var endpoint = ByName(id);
        var op = endpoint.Metadata.GetMetadata<StoreEndpointRegistration.Operation>()!;
        Assert.Equal(id, op.Id);
        Assert.Equal(method, op.Method);
        Assert.Equal(path, op.Path);
        var template = id == "ChangeOrderStatus" ? "/orders/{orderId:guid}/status" : path;
        Assert.Equal("/api/v1" + template, endpoint.RoutePattern.RawText);
        Assert.Equal(method, Assert.Single(endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods));
    }

    [Fact]
    public void Default_problem_and_vendor_media_are_distinct()
    {
        var metadata = ByName("ValidateProduct").Metadata;
        Assert.Equal(typeof(Problem), metadata.GetMetadata<ProducesDefaultResponseTypeAttribute>()!.Type);
        var accepts = metadata.GetMetadata<IAcceptsMetadata>()!;
        Assert.False(accepts.IsOptional);
        Assert.Equal(ProductMedia, Assert.Single(accepts.ContentTypes));
        Assert.Equal(typeof(ProductInput), accepts.RequestType);
        var output = Assert.Single(metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>(), m => m.StatusCode == 202);
        Assert.Equal(typeof(ProductOutput), output.Type);
        Assert.Equal(ProductMedia, Assert.Single(output.ContentTypes));
        Assert.True(ByName("Orders_search").Metadata.GetMetadata<IAcceptsMetadata>()!.IsOptional);
        Assert.NotNull(ByName("InspectStock").Metadata.GetMetadata<ObsoleteAttribute>());
        Assert.Equal("Filter orders and limit the result count.",
            ByName("ListOrders").Metadata.GetMetadata<IEndpointDescriptionMetadata>()!.Description);
    }

    [Theory]
    [InlineData("limit=1", 200)]
    [InlineData("limit=50", 200)]
    [InlineData("limit=51", 400)]
    [InlineData("limit=2147483648", 400)]
    [InlineData("limit=0", 400)]
    [InlineData("limit=", 400)]
    [InlineData("cursor=0", 200)]
    [InlineData("cursor=-1", 400)]
    [InlineData("tags=", 400)]
    [InlineData("tags=a&tags=b&tags=c&tags=d&tags=e&tags=f&tags=g&tags=h", 200)]
    [InlineData("tags=a&tags=b&tags=c&tags=d&tags=e&tags=f&tags=g&tags=h&tags=i", 400)]
    [InlineData("status=in-progress", 200)]
    [InlineData("status=InProgress", 400)]
    [InlineData("status=0", 400)]
    [InlineData("status=pending&status=pending", 400)]
    public async Task Query_boundary(string query, int status) =>
        await Send("GET", "orders?" + query, status, dispatched: status == 200 ? 1 : 0);

    [Theory]
    [InlineData("POST", "checks", 400, null)]
    [InlineData("POST", "checks", 400, "null")]
    [InlineData("POST", "checks", 400, "{")]
    [InlineData("POST", "checks", 400, "[]")]
    [InlineData("POST", "checks", 400, "{}")]
    [InlineData("POST", "orders/search", 200, null)]
    [InlineData("POST", "orders/search", 400, "null")]
    [InlineData("POST", "orders/search", 400, "{")]
    public async Task Body_presence_and_shape(string method, string path, int status, string? json) =>
        await Send(method, path, status, json, media: path == "checks" ? ProductMedia : "application/json",
            dispatched: status == 200 ? 1 : 0);
}
