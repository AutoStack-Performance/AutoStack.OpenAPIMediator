using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Emitters.Responses;
using AutoStack.OpenAPIMediator.Generator.Pipeline;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AutoStack.OpenAPIMediator.Generator.Contexts;

internal sealed record HandlerSource(OperationContext Operation, ModelPipeline Models,
    string MessageType, List<Binding> Parameters, ResponseEmitter Responses, string Policy);

internal sealed record HandlerContext(ExpressionSyntax Mapping, string Signature, ImmutableArray<string> Statements)
{
    internal HandlerContext Append(params string[] statements) =>
        this with { Statements = Statements.AddRange(statements) };

    internal HandlerContext Configure(string suffix) =>
        this with { Mapping = SyntaxFactory.ParseExpression(Mapping + suffix) };
}
