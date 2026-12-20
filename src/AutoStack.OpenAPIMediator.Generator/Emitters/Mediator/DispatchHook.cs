using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Mediator;

// Early output cannot depend on user syntax. Deferred hosts can discover the partial
// implementation without a build item, and ordinary handlers still dispatch directly.
internal sealed record DispatchHook(string Endpoint, string Signature)
{
    internal static IncrementalValueProvider<ImmutableArray<string>> Discover(IncrementalGeneratorInitializationContext context) =>
        context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is MethodDeclarationSyntax { Identifier.ValueText: "DispatchAsync", Parent: ClassDeclarationSyntax } method &&
                method.Modifiers.Any(SyntaxKind.PartialKeyword) && (method.Body != null || method.ExpressionBody != null),
            static (ctx, ct) => ctx.SemanticModel.GetDeclaredSymbol((ClassDeclarationSyntax)ctx.Node.Parent!, ct)?.ToDisplayString())
            .Where(static name => name != null).Select(static (name, _) => name!).Collect();

    internal static Artifact Bind(Artifact file, ImmutableArray<string> implementations, CancellationToken ct)
    {
        if (file.Dispatch is not { } hook || !implementations.Contains(hook.Endpoint, StringComparer.Ordinal)) return file;
        ct.ThrowIfCancellationRequested();
        var unit = SyntaxFactory.ParseCompilationUnit(file.Text);
        var endpoint = unit.Members.OfType<FileScopedNamespaceDeclarationSyntax>().Single().Members.OfType<ClassDeclarationSyntax>().Single();
        var handler = endpoint.Members.OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == "HandleAsync");
        var call = handler.DescendantNodes().OfType<InvocationExpressionSyntax>().Single(invocation =>
            invocation.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "sender" },
                Name.Identifier.ValueText: "Send" });
        var dispatch = SyntaxFactory.ParseExpression($"DispatchAsync({call.ArgumentList.Arguments[0]}, http, sender, ct)");
        var updated = endpoint.ReplaceNode(call, dispatch.WithTriviaFrom(call))
            .AddMembers(SyntaxFactory.ParseMemberDeclaration(hook.Signature)!);
        return file with { Text = unit.ReplaceNode(endpoint, updated).ToFullString() };
    }
}
