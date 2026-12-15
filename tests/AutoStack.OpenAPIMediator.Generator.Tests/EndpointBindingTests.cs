using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    [Theory]
    [InlineData("Queries")]
    [InlineData("Commands")]
    [InlineData("Models,Commands,Queries")]
    public void Application_outputs_are_independent_of_aspnet(string outputs)
    {
        var result = Generate(Sample(), outputs);
        Assert.NotEmpty(result.GeneratedSources);
        foreach (var file in result.GeneratedSources)
        {
            var text = file.SourceText.ToString();
            Assert.DoesNotContain("Microsoft.AspNetCore", text);
            Assert.DoesNotContain("AsParameters", text);
            Assert.DoesNotContain("[From", text);
        }
    }

    [Fact]
    public void Endpoint_owns_mixed_binding_and_message_construction()
    {
        var result = Generate(Sample(), "Endpoints");
        var patch = Assert.Single(result.GeneratedSources,
            file => file.HintName.EndsWith(".ChangeOrderStatusCommandEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("[FromRoute(Name = \"orderId\")] Guid boundOrderId", patch);
        Assert.Contains("[FromHeader(Name = \"If-Match\")] string boundIfMatch", patch);
        Assert.Contains("[FromBody] global::Example.Shop.Models.ChangeOrderStatusRequest boundInput", patch);
        Assert.Contains("new global::Example.Shop.Commands.ChangeOrderStatusCommand(boundOrderId, boundIfMatch, boundInput)", patch);
        Assert.DoesNotContain(result.GeneratedSources, f => f.SourceText.ToString().Contains("AsParameters"));
    }

    [Fact]
    public void Changing_the_binding_source_preserves_the_message()
    {
        var query = Spec.Replace("operationId: ListItems", """
            operationId: ListItems
                  parameters:
                    - {name: trace-id, in: query, required: true, schema: {type: string}}
            """);
        var header = query.Replace("in: query", "in: header");
        string Message(string input) => Assert.Single(Generate(input, "Queries").GeneratedSources).SourceText.ToString();
        Assert.Equal(Message(query), Message(header));
        Assert.Contains("string TraceId", Message(query));
        Assert.Contains(Generate(header, "Endpoints").GeneratedSources,
            f => f.SourceText.ToString().Contains("[FromHeader(Name = \"trace-id\")] string boundTraceId"));
    }
}
