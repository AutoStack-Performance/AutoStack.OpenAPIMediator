using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    private const string Delivery = """
        openapi: 3.1.0
        info: {title: Delivery, version: '1'}
        security: []
        webhooks:
          notice:
            post:
              operationId: ReceiveNotice
              x-openapi-mediator: {route: /notices}
              responses: {'204': {description: Accepted}}
        paths:
          /orders:
            post:
              operationId: Order
              callbacks:
                notify:
                  '{$request.header.X-Notify}':
                    post:
                      operationId: SendNotice
                      x-openapi-mediator: {generate: true}
                      requestBody:
                        required: true
                        content:
                          application/json: {schema: {type: integer}}
                      responses: {'204': {description: Sent}}
              responses: {'204': {description: OK}}
        """;

    [Fact]
    public void Webhook_and_callback_generation_are_separate_and_opt_in()
    {
        var run = Generate(Delivery);
        Assert.Empty(run.Diagnostics);
        var sources = string.Join("\n", run.GeneratedSources.Select(s => s.SourceText.ToString()));
        Assert.Contains("MapPost(\"/notices\"", sources);
        Assert.Contains("class SendNotice", sources);
        Assert.Contains("destination.BaseAddress", sources);
        Assert.DoesNotContain("SendNoticeCommand", sources);
        var skipped = Generate(Delivery.Replace("route: /notices", "generate: false").Replace("generate: true", "generate: false"));
        Assert.Empty(skipped.Diagnostics);
        Assert.DoesNotContain(skipped.GeneratedSources, f => f.HintName.Contains("Notice"));
    }

    [Theory]
    [InlineData("route: /notices", "route: 'https://example.org'", "OAM104")]
    [InlineData("route: /notices", "generate: true", "OAM104")]
    [InlineData("route: /notices", "route: /orders", "OAM103")]
    [InlineData("application/json", "text/plain", "OAM105")]
    public void Delivery_errors_are_diagnostic(string before, string after, string id) =>
        Assert.Contains(Generate(Delivery.Replace(before, after)).Diagnostics, d => d.Id == id);

    [Fact]
    public void Contract_export_is_opt_in_and_preserves_generated_operations()
    {
        Assert.DoesNotContain(Generate(Spec).GeneratedSources, f => f.HintName.EndsWith("Export.g.cs"));
        Assert.Contains(Generate(Spec, "OpenApi").Diagnostics, d => d.Id == "OAM008");
        var run = Generate(Spec, "Endpoints;OpenApi");
        Assert.Empty(run.Diagnostics);
        var source = Assert.Single(run.GeneratedSources, f => f.HintName.EndsWith("Export.g.cs")).SourceText.ToString();
        Assert.Contains("AddOperationTransformer", source);
        Assert.Contains("AddDocumentTransformer", source);
        Assert.Contains("ListItems", source);
    }

    [Theory]
    [InlineData("upload: stream", "upload: invalid")]
    [InlineData("upload: stream}", "upload: stream, generate: maybe}")]
    public void Uploads_require_an_explicit_stream_mode(string before, string after)
    {
        var result = Generate(Sample("store32.openapi.yaml").Replace(before, after));
        Assert.Contains(result.Diagnostics, d => d.Id is "OAM105" or "OAM005");
        Assert.Empty(result.GeneratedSources);
    }
}
