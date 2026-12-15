using AutoStack.OpenAPIMediator.Generator.Contexts;
using AutoStack.OpenAPIMediator.Generator.Pipeline;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Metadata;

internal sealed class OperationMetadataEmitter : IEmitter<OperationContext, EndpointContext>
{
    public EndpointContext Emit(OperationContext source, EndpointContext context, CancellationToken cancellationToken)
    {
        var expression = context.Mapping;
        if (source.Operation.Tags is { Count: > 0 } tags)
        {
            var args = tags.Select(t => t.Name!).OrderBy(n => n, StringComparer.Ordinal)
                .Select(n => Argument(LiteralExpression(SyntaxKind.StringLiteralExpression, Literal(n))));
            expression = InvocationExpression(MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                expression, IdentifierName("WithTags")), ArgumentList(SeparatedList(args)));
        }
        if (source.Operation.Deprecated)
            expression = InvocationExpression(MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression,
                expression, IdentifierName("WithMetadata"))).AddArgumentListArguments(Argument(ParseExpression("new ObsoleteAttribute()")));
        return context with { Mapping = expression };
    }
}
