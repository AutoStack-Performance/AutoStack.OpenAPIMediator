using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Store.Models;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    private RouteEndpoint[] Routes => ((IEndpointRouteBuilder)app).DataSources
        .SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().ToArray();

    [Fact]
    public void Every_generated_operation_has_a_unique_name_and_expected_metadata()
    {
        var routes = Routes.Where(r => r.Metadata.GetMetadata<IExcludeFromDescriptionMetadata>()?.ExcludeFromDescription != true).ToArray();
        Assert.Equal(132, routes.Length);
        var named = routes.Where(r => r.Metadata.GetMetadata<IEndpointNameMetadata>() != null)
            .ToDictionary(r => r.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName!);
        Assert.Equal(132, named.Count);
        Assert.NotNull(named["InspectBin"].Metadata.GetMetadata<ObsoleteAttribute>());
        Assert.Equal("List orders", named["ListOrders"].Metadata.GetMetadata<IEndpointSummaryMetadata>()!.Summary);
        Assert.Contains("Orders", named["ListOrders"].Metadata.GetMetadata<ITagsMetadata>()!.Tags);
        var handler = named["InspectBin"].Metadata.GetMetadata<System.Reflection.MethodInfo>()!;
        var state = handler.GetParameters().Single(p =>
            p.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.FromQueryAttribute), false)
                .Cast<Microsoft.AspNetCore.Mvc.FromQueryAttribute>().Any(a => a.Name == "stock-state"));
        var description = Assert.Single(state.GetCustomAttributes(typeof(System.ComponentModel.DescriptionAttribute), false));
        Assert.Equal("Supply stock-state", ((System.ComponentModel.DescriptionAttribute)description).Description);
        Assert.Equal(typeof(Store.Warehouse.Models.Failure), named["RegisterBatch"].Metadata
            .GetMetadata<Microsoft.AspNetCore.Mvc.ProducesDefaultResponseTypeAttribute>()!.Type);
        var create = named["CreateOrder"].Metadata;
        Assert.Contains("application/json", create.GetMetadata<IAcceptsMetadata>()!.ContentTypes);
        Assert.Contains(create.GetOrderedMetadata<IProducesResponseTypeMetadata>(), p => p.StatusCode == 201 && p.Type == typeof(Order));
        Assert.Contains(create.GetOrderedMetadata<IProducesResponseTypeMetadata>(), p => p.StatusCode == 400 && p.Type == typeof(Problem));
    }

    [Fact]
    public async Task Endpoint_passes_request_cancellation_to_the_real_handler()
    {
        var endpoint = Routes.Single(r => r.RoutePattern.RawText?.EndsWith("/summary") == true);
        using var source = new CancellationTokenSource();
        await using var scope = app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider, RequestAborted = source.Token };
        source.Cancel();
        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => endpoint.RequestDelegate!(context));
        Assert.Equal(source.Token, exception.CancellationToken);
        Assert.Equal(0, Orders.Dispatches);
    }

    [Fact]
    public void Presence_is_independent_of_default_values()
    {
        var input = JsonSerializer.Deserialize<OrderInput>("""
            {"reference":"abc","quantity":1,"metadata":{"source":"","revision":0,"enabled":false},"tags":[]}
            """)!;
        Assert.True(input.MetadataSpecified);
        Assert.True(input.Metadata!.EnabledSpecified);
        Assert.False(input.Metadata.Enabled);
        Assert.True(input.Metadata.RevisionSpecified);
        Assert.Equal("", input.Metadata.Source);
        Assert.True(input.TagsSpecified);
        Assert.Empty(input.Tags!);
        Assert.False(input.AddressSpecified);
    }
}
