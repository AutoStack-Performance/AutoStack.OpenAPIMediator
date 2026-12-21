using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Mediator;

// The same partials must be visible to every stage, including model generation.
// Project only namespace, name and the cache decision so edits to handlers do not regenerate documents.
internal sealed record MessagePartial(string Name, string Namespace, int Seconds)
{
    internal static IncrementalValueProvider<string> Discover(IncrementalGeneratorInitializationContext context) =>
        context.AdditionalTextsProvider
            .Where(static file => file.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Where(static pair => pair.Right.GetOptions(pair.Left)
                .TryGetValue("build_metadata.AdditionalFiles.OamMessageSource", out var enabled) && enabled == "true")
            .Select(static (pair, _) => pair.Left)
            .Combine(context.ParseOptionsProvider)
            .SelectMany(static (pair, ct) => Read(pair.Left, (CSharpParseOptions)pair.Right, ct))
            .Collect()
            .Select(static (items, _) => string.Join("\n", items.Distinct()
                .Select(p => p.Name + "|" + p.Namespace + "|" + p.Seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)).OrderBy(v => v, StringComparer.Ordinal)));

    private static ImmutableArray<MessagePartial> Read(AdditionalText file, CSharpParseOptions options, CancellationToken ct)
    {
        if (file.GetText(ct) is not { } text) return [];
        // Most source files are handlers or validators. Avoid parsing them, but allow
        // escaped identifiers such as ListItems\u0051uery to reach Roslyn.
        var source = text.ToString();
        if (!source.Contains("partial") || !source.Contains("record") ||
            !source.Contains("Command") && !source.Contains("Query") && !source.Contains("\\")) return [];
        var root = CSharpSyntaxTree.ParseText(text, options, file.Path, ct).GetCompilationUnitRoot(ct);
        var result = ImmutableArray.CreateBuilder<MessagePartial>();
        foreach (var record in root.DescendantNodes(static n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                     .OfType<RecordDeclarationSyntax>())
        {
            ct.ThrowIfCancellationRequested();
            if (!record.IsKind(SyntaxKind.RecordDeclaration) || record.TypeParameterList != null ||
                !record.Modifiers.Any(SyntaxKind.PartialKeyword) || record.Modifiers.Any(SyntaxKind.FileKeyword)) continue;
            var name = record.Identifier.ValueText;
            if (!name.EndsWith("Command", StringComparison.Ordinal) && !name.EndsWith("Query", StringComparison.Ordinal)) continue;
            var parts = record.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse()
                .SelectMany(n => n.Name.DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken)).Select(t => t.Text));
            var seconds = 0;
            foreach (var attribute in record.AttributeLists.SelectMany(list => list.Attributes))
            {
                if (attribute.Name.GetLastToken().ValueText is not ("OpenApiCacheForUser" or "OpenApiCacheForUserAttribute")) continue;
                seconds = seconds == 0 && attribute.ArgumentList?.Arguments.Count == 1 &&
                    attribute.ArgumentList.Arguments[0] is
                    { NameEquals.Name.Identifier.ValueText: "Seconds", Expression: LiteralExpressionSyntax { Token.Value: int value } }
                    && value > 0 ? value : -1;
            }
            result.Add(new(name, string.Join(".", parts), seconds));
        }
        return result.ToImmutable();
    }
}
