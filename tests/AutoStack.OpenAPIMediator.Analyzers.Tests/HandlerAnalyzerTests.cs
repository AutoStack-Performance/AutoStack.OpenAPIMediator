using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace AutoStack.OpenAPIMediator.Analyzers.Tests;

public sealed class HandlerAnalyzerTests
{
    private static readonly MetadataReference Core = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
    private static readonly CSharpCompilationOptions Options = new(OutputKind.DynamicallyLinkedLibrary);

    private static CompilationReference Reference(string name, string source, params MetadataReference[] refs) =>
        CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(source)], [Core, .. refs], Options).ToMetadataReference();

    private static readonly CompilationReference Api = Reference("Api", """
        namespace Microsoft.AspNetCore.Http { public class HttpContext {} }
        namespace Mediator
        {
            public interface IQuery<T> {}
            public interface ICommand<T> {}
            public interface IQueryHandler<M,T> {}
            public interface ICommandHandler<M,T> {}
        }
        """);
    private static readonly CompilationReference App = Reference("App", """
        public class Overloaded : Mediator.IQuery<int> { public Overloaded(){} public Overloaded(int i){} }
        public class Read : Mediator.IQuery<int> {}
        public class Write : Mediator.ICommand<string> {}
        """, Api);

    [Theory]
    [InlineData("Read", "", "OAM304")]
    [InlineData("Write", "", "OAM303")]
    [InlineData("Overloaded", "class Real : IQueryHandler<Overloaded,int> {}", null)]
    [InlineData("Unknown", "", "OAM309")]
    [InlineData("Local", "class Local : IQuery<int> {}", "OAM308")]
    [InlineData("Read", "class Wrong : IQueryHandler<Read,string> {}", "OAM306")]
    [InlineData("Read", "class First : IQueryHandler<Read,int> {} class Second : First {}", "OAM305")]
    [InlineData("Read", "abstract class Base : IQueryHandler<Read,int> {} partial class Real : Base {} partial class Real {}", null)]
    [InlineData("Write", "class Real : ICommandHandler<Write,string> {} class Extra : IQueryHandler<Read,int> {}", null)]
    public async Task Checks_exact_message_and_response_across_assemblies(string name, string handlers, string? id)
    {
        var host = CSharpCompilation.Create("Host", [CSharpSyntaxTree.ParseText($$"""
            using Mediator;
            [assembly: System.Reflection.AssemblyMetadata("OpenApiMediator.Message", "{{name}}")]
            {{handlers}}
            """)], [Core, Api, App], Options);
        var diagnostics = await host.WithAnalyzers([new HandlerAnalyzer()]).GetAnalyzerDiagnosticsAsync();
        if (id == null) Assert.Empty(diagnostics);
        else Assert.Equal(id, Assert.Single(diagnostics).Id);
    }

    private sealed class Disabled : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Settings();
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;

        private sealed class Settings : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value)
            {
                value = "false";
                return key == "build_property.OpenApiMediatorValidateHandlers";
            }
        }
    }

    [Fact]
    public async Task Host_can_disable_handler_checks()
    {
        var host = CSharpCompilation.Create("Host", [CSharpSyntaxTree.ParseText("""
            [assembly: System.Reflection.AssemblyMetadata("OpenApiMediator.Message", "Read")]
            """)], [Core, Api, App], Options);
        var options = new AnalyzerOptions([], new Disabled());
        Assert.Empty(await host.WithAnalyzers([new HandlerAnalyzer()], options).GetAnalyzerDiagnosticsAsync());
    }

    [Fact]
    public async Task A_handler_in_a_referenced_library_is_visible()
    {
        var handlers = Reference("Handlers", "public class Real : Mediator.IQueryHandler<Read,int> {}", Api, App);
        var host = CSharpCompilation.Create("Host", [CSharpSyntaxTree.ParseText("""
            [assembly: System.Reflection.AssemblyMetadata("OpenApiMediator.Message", "Read")]
            """)], [Core, Api, App, handlers], Options);
        Assert.Empty(await host.WithAnalyzers([new HandlerAnalyzer()]).GetAnalyzerDiagnosticsAsync());
    }
}
