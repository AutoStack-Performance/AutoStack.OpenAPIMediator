using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace AutoStack.OpenAPIMediator.Analyzers.Tests;

public sealed class DeclarationTests
{
    private static readonly MetadataReference Core = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);

    [Theory]
    [InlineData("public sealed partial record Example { public int Id => 1; }", true)]
    [InlineData("public sealed partial record Example(int Extra);", true)]
    [InlineData("public sealed partial record Example { public bool IsNew => Id == 0; }", false)]
    public async Task Handwritten_partial_must_preserve_generated_binding(string declaration, bool conflict)
    {
        var generated = CSharpSyntaxTree.ParseText("public sealed partial record Example(int Id);",
            path: "OpenApiMediatorGenerator/Example.g.cs");
        var user = CSharpSyntaxTree.ParseText(declaration, path: "Example.cs");
        var compilation = CSharpCompilation.Create("App", [generated, user], [Core]);
        var diagnostics = await compilation.WithAnalyzers([new HandlerAnalyzer()]).GetAnalyzerDiagnosticsAsync();
        if (!conflict) Assert.Empty(diagnostics);
        else
        {
            var diagnostic = Assert.Single(diagnostics);
            Assert.Equal("OAM307", diagnostic.Id);
            Assert.Equal("Example.cs", diagnostic.Location.SourceTree!.FilePath);
        }
    }

    [Fact]
    public async Task Invalid_host_gets_actionable_dependency_and_version_diagnostics()
    {
        var host = CSharpCompilation.Create("Host", [CSharpSyntaxTree.ParseText("""
            [assembly: System.Reflection.AssemblyMetadata("OpenApiMediator.Message", "Read")]
            [assembly: System.Runtime.Versioning.TargetFramework(".NETCoreApp,Version=v9.0")]
            """, new CSharpParseOptions(LanguageVersion.CSharp13))], [Core]);
        var diagnostics = await host.WithAnalyzers([new HandlerAnalyzer()]).GetAnalyzerDiagnosticsAsync();
        Assert.Equal(new[] { "OAM300", "OAM301", "OAM302" }, diagnostics.Select(d => d.Id).Order());
    }
}
