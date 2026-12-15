using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace AutoStack.OpenAPIMediator.Generator.Syntax;

internal static class ExpressionExtensions
{
    // Method names are generator constants. Contract text always enters the tree as a literal.
    internal static InvocationExpressionSyntax InvokeWithString(
        this ExpressionSyntax target, string method, string value)
    {
        var member = MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, target, IdentifierName(method));
        var literal = LiteralExpression(SyntaxKind.StringLiteralExpression, Literal(value));
        return InvocationExpression(member).AddArgumentListArguments(Argument(literal));
    }
}
