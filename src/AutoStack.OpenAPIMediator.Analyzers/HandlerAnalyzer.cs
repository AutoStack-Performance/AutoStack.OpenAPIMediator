using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AutoStack.OpenAPIMediator.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class HandlerAnalyzer : DiagnosticAnalyzer
{
    private static DiagnosticDescriptor Rule(string id, string title) =>
        new(id, title, "{0}", "OpenApiMediator", DiagnosticSeverity.Error, true);

    private static readonly DiagnosticDescriptor Dependency = Rule("OAM300", "Missing Mediator reference");
    private static readonly DiagnosticDescriptor Http = Rule("OAM301", "Missing ASP.NET Core reference");
    private static readonly DiagnosticDescriptor Version = Rule("OAM302", "Incompatible compilation target");
    private static readonly DiagnosticDescriptor Partial = Rule("OAM307", "Conflicting partial declaration");
    private static readonly DiagnosticDescriptor Command = Rule("OAM303", "Missing command handler");
    private static readonly DiagnosticDescriptor Query = Rule("OAM304", "Missing query handler");
    private static readonly DiagnosticDescriptor Multiple = Rule("OAM305", "Multiple handlers");
    private static readonly DiagnosticDescriptor Result = Rule("OAM306", "Wrong handler response");
    private static readonly DiagnosticDescriptor Layout = Rule("OAM308", "Incompatible generation layout");
    private static readonly DiagnosticDescriptor Missing = Rule("OAM309", "Missing generated message");
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [Dependency, Http, Command, Query, Multiple, Result, Layout, Missing, Version, Partial];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationAction(Analyze);
        context.RegisterSymbolAction(AnalyzePartial, SymbolKind.NamedType);
    }

    private static void AnalyzePartial(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.DeclaringSyntaxReferences.Length < 2) return;
        var generated = type.DeclaringSyntaxReferences.FirstOrDefault(r =>
            r.SyntaxTree.FilePath.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) &&
            r.SyntaxTree.FilePath.IndexOf("OpenApiMediatorGenerator", StringComparison.Ordinal) >= 0);
        if (generated?.GetSyntax(context.CancellationToken) is not RecordDeclarationSyntax record) return;
        var names = record.ParameterList?.Parameters.Select(p => p.Identifier.ValueText)
            .Concat(record.Members.OfType<PropertyDeclarationSyntax>().Select(p => p.Identifier.ValueText))
            ?? record.Members.OfType<PropertyDeclarationSyntax>().Select(p => p.Identifier.ValueText);
        var reserved = new HashSet<string>(names, StringComparer.Ordinal);
        foreach (var part in type.DeclaringSyntaxReferences.Where(r => r != generated))
        {
            if (part.GetSyntax(context.CancellationToken) is not TypeDeclarationSyntax declaration) continue;
            if (declaration is not RecordDeclarationSyntax || !declaration.Modifiers.Any(SyntaxKind.PartialKeyword) ||
                declaration.ParameterList != null && record.ParameterList != null || declaration.Members.OfType<PropertyDeclarationSyntax>()
                    .Any(p => reserved.Contains(p.Identifier.ValueText)))
                context.ReportDiagnostic(Diagnostic.Create(Partial, declaration.Identifier.GetLocation(),
                    $"Extend {type.Name} using a partial record without redeclaring generated members."));
        }
    }

    private static void Analyze(CompilationAnalysisContext context)
    {
        var compilation = context.Compilation;
        var messages = compilation.Assembly.GetAttributes().Where(a =>
            a.AttributeClass?.ToDisplayString() == "System.Reflection.AssemblyMetadataAttribute" &&
            a.ConstructorArguments.Length == 2 && a.ConstructorArguments[0].Value as string == "OpenApiMediator.Message").ToArray();
        if (messages.Length == 0) return;
        void Error(DiagnosticDescriptor descriptor, string message, AttributeData attribute) =>
            context.ReportDiagnostic(Diagnostic.Create(descriptor,
                attribute.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation(), message));

        var framework = compilation.Assembly.GetAttributes().FirstOrDefault(a =>
            a.AttributeClass?.ToDisplayString() == "System.Runtime.Versioning.TargetFrameworkAttribute");
        if (framework?.ConstructorArguments.FirstOrDefault().Value is string target &&
            (!target.StartsWith(".NETCoreApp,Version=v", StringComparison.Ordinal) ||
                !System.Version.TryParse(target.Substring(target.IndexOf('=') + 2), out var version) ||
                version.Major < 11) ||
            compilation is CSharpCompilation csharp && (int)csharp.LanguageVersion < 1500 &&
            compilation.SyntaxTrees.FirstOrDefault()?.Options is CSharpParseOptions { SpecifiedLanguageVersion: not LanguageVersion.Default })
            Error(Version, "Target net11.0 and C# 15 or later.", messages[0]);

        var command = compilation.GetTypeByMetadataName("Mediator.ICommand`1");
        var query = compilation.GetTypeByMetadataName("Mediator.IQuery`1");
        var handleCommand = compilation.GetTypeByMetadataName("Mediator.ICommandHandler`2");
        var handleQuery = compilation.GetTypeByMetadataName("Mediator.IQueryHandler`2");
        if (compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Http.HttpContext") == null)
            Error(Http, "Reference Microsoft.AspNetCore.App in the host.", messages[0]);
        if (command == null || query == null || handleCommand == null || handleQuery == null)
        {
            Error(Dependency, "Reference Mediator.Abstractions in the host.", messages[0]);
            return;
        }
        if (context.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(
            "build_property.OpenApiMediatorValidateHandlers", out var enabled) &&
            string.Equals(enabled, "false", StringComparison.OrdinalIgnoreCase)) return;

        var comparer = SymbolEqualityComparer.Default;
        var contracts = new Dictionary<INamedTypeSymbol, (INamedTypeSymbol Handler, bool Query)>(comparer)
        {
            [command] = (handleCommand, false), [query] = (handleQuery, true)
        };
        foreach (var kind in new[] { "Command", "Query" })
        {
            if (compilation.GetTypeByMetadataName("Mediator.IStream" + kind + "`1") is { } stream &&
                compilation.GetTypeByMetadataName("Mediator.IStream" + kind + "Handler`2") is { } handler)
                contracts[stream] = (handler, kind == "Query");
        }
        var handlers = compilation.SourceModule.ReferencedAssemblySymbols
            .Where(a => a.Modules.Any(m => m.ReferencedAssemblySymbols.Contains(command.ContainingAssembly, comparer)))
            .Concat([compilation.Assembly])
            .SelectMany(a => Types(a.GlobalNamespace, context.CancellationToken))
            .Where(t => !t.IsAbstract && !t.IsGenericType && t.TypeKind is TypeKind.Class or TypeKind.Struct)
            .SelectMany(t => t.AllInterfaces)
            .Where(i => contracts.Values.Any(c => comparer.Equals(i.OriginalDefinition, c.Handler)))
            .ToLookup(i => i.TypeArguments[0], comparer);
        foreach (var marker in messages)
        {
            var name = (string)marker.ConstructorArguments[1].Value!;
            var message = compilation.GetTypeByMetadataName(name);
            var contract = message?.AllInterfaces.FirstOrDefault(i => contracts.ContainsKey(i.OriginalDefinition));
            if (message == null || contract == null)
            {
                Error(Missing, $"Reference the project generating {name}.", marker);
                continue;
            }
            if (comparer.Equals(message.ContainingAssembly, compilation.Assembly))
            {
                Error(Layout, $"Generate {name} in a project referenced by the endpoint host.", marker);
                continue;
            }
            var (handler, isQuery) = contracts[contract.OriginalDefinition];
            var expected = handler.Construct(message, contract.TypeArguments[0]);
            var matches = handlers[message].ToArray();
            if (matches.Length == 0) Error(isQuery ? Query : Command, $"Implement {expected}.", marker);
            else if (matches.Length > 1) Error(Multiple, $"Expected exactly one {expected}.", marker);
            else if (!comparer.Equals(matches[0], expected)) Error(Result, $"Expected {expected}, found {matches[0]}.", marker);
        }
    }

    private static IEnumerable<INamedTypeSymbol> Types(INamespaceOrTypeSymbol scope, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (var member in scope.GetMembers().OfType<INamespaceOrTypeSymbol>())
        {
            if (member is INamedTypeSymbol type) yield return type;
            foreach (var nested in Types(member, ct)) yield return nested;
        }
    }
}
