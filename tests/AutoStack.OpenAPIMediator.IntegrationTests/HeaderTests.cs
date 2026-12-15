using System.Reflection;
using System.Text;
using Mediator;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Store.Models;
using Store.Results;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests
{
    // Inject invalid handler output at the sender boundary without adding a broken route to Store.
    public class ResultSender : DispatchProxy
    {
        public CreateOrderResult Result { get; set; } = null!;

        protected override object Invoke(MethodInfo? method, object?[]? args)
        {
            Assert.Equal("Send", method!.Name);
            return ValueTask.FromResult(Result);
        }
    }

    private sealed class Services(ISender sender, IServiceProvider services) : IServiceProvider
    {
        public object? GetService(Type type) => type == typeof(ISender) ? sender : services.GetService(type);
    }

    private sealed class WithBody : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    [Theory]
    [InlineData(null, "/api/v1/orders")]
    [InlineData("", "/api/v1/orders")]
    [InlineData("unquoted", "/api/v1/orders")]
    [InlineData("*", "/api/v1/orders")]
    [InlineData("\"non-ascii-\u00e9\"", "/api/v1/orders")]
    [InlineData("\"control-\u007f\"", "/api/v1/orders")]
    [InlineData("\"ok\"\r\nExtra: injected", "/api/v1/orders")]
    [InlineData("\"ok\"", null)]
    public async Task Invalid_response_headers_are_rejected_before_writing(string? etag, string? location)
    {
        var endpoint = Routes.Single(r => r.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "CreateOrder");
        var sender = DispatchProxy.Create<ISender, ResultSender>();
        ((ResultSender)sender).Result = new CreateOrderResult(new Order
        {
            Id = Guid.NewGuid(), Quantity = 1, Reference = "abc", Status = OrderStatus.Pending
        }, etag!, location == null ? null! : new Uri(location, UriKind.Relative));
        await using var scope = app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = new Services(sender, scope.ServiceProvider) };
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new WithBody());
        context.Request.Method = HttpMethods.Post;
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(Valid));
        context.Request.ContentLength = context.Request.Body.Length;
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => endpoint.RequestDelegate!(context));
        Assert.Equal(location == null ? "Invalid Location" : "Invalid ETag", ex.Message);
        Assert.False(context.Response.HasStarted);
        Assert.False(context.Response.Headers.ContainsKey("ETag"));
        Assert.False(context.Response.Headers.ContainsKey("Location"));
    }
}
