using AutoStack.OpenAPIMediator.Core;
using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.OpenApi;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed class EmitterPipelineTests
{
    [Fact]
    public void Metadata_is_appended_in_order_and_contract_text_is_a_string_literal()
    {
        const string summary = "An \"order\"\nwith a second line";
        var operation = new OpenApiOperation { OperationId = "getOrder", Summary = summary, Description = "Details" };
        var source = new OperationContext(new OpenApiDocument(), "/orders", new OpenApiPathItem(), HttpMethod.Get, operation);
        var initial = new EndpointContext(SyntaxFactory.IdentifierName("mapping"));

        var output = EndpointPipeline.Metadata.Execute(source, initial, CancellationToken.None);

        Assert.Equal("mapping", initial.Mapping.ToString());
        var parsed = SyntaxFactory.ParseExpression(output.Mapping.NormalizeWhitespace().ToFullString());
        Assert.False(parsed.ContainsDiagnostics);
        var calls = parsed.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Reverse().ToArray();
        Assert.Equal(new[] { "WithName", "WithSummary", "WithDescription" },
            calls.Select(c => ((MemberAccessExpressionSyntax)c.Expression).Name.ToString()));
        Assert.Equal(summary, Assert.IsType<LiteralExpressionSyntax>(calls[1].ArgumentList.Arguments[0].Expression).Token.ValueText);
    }

    [Fact]
    public void Cancellation_stops_the_chain_between_emitters()
    {
        using var cancellation = new CancellationTokenSource();
        var pipeline = new EmitterPipeline<string, string>(new Cancel(cancellation), new Unexpected());
        Assert.Throws<OperationCanceledException>(() => pipeline.Execute("", "", cancellation.Token));
    }

    private sealed class Cancel(CancellationTokenSource source) : IEmitter<string, string>
    {
        public string Emit(string input, string context, CancellationToken cancellationToken)
        {
            source.Cancel();
            return context;
        }
    }

    private sealed class Unexpected : IEmitter<string, string>
    {
        public string Emit(string input, string context, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Execution continued after cancellation.");
    }
}
