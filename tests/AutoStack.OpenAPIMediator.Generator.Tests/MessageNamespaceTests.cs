using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    private sealed class MessageOptions(string flags) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options(flags);
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) =>
            textFile.Path.EndsWith(".cs") ? new SourceOptions() : GlobalOptions;

        private sealed class SourceOptions : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value)
            {
                value = key == "build_metadata.AdditionalFiles.OamMessageSource" ? "true" : "";
                return value != "";
            }
        }
    }

    private static GeneratorDriver Messages(File source, string spec = Spec, string flags = "Queries,Commands,Endpoints")
    {
        const string settings = """
            [assembly: OpenApiMessageNamespace(Commands = "Example.Commands", Queries = "Example.Reads")]
            """;
        return CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(spec), new File(settings, "OpenApiMediator.cs"), source], optionsProvider: new MessageOptions(flags));
    }

    [Theory]
    [InlineData(@"namespace Sales; public sealed partial record ListItems\u0051uery;", "Sales")]
    [InlineData("namespace Sales; public sealed partial record ListItemsQuery;", "Sales")]
    [InlineData("namespace Sales { namespace Stock { public partial record class ListItemsQuery; } }", "Sales.Stock")]
    [InlineData("namespace Sales; partial record ListItemsQuery; partial record ListItemsQuery;", "Sales")]
    [InlineData("namespace Sales; class Container { public partial record ListItemsQuery; }", "Example.Reads")]
    [InlineData("namespace Sales; partial record ListItemsQuery<T>;", "Example.Reads")]
    [InlineData("namespace Sales; partial record struct ListItemsQuery;", "Example.Reads")]
    [InlineData("namespace Sales; // partial record ListItemsQuery;", "Example.Reads")]
    [InlineData("namespace Sales; public record ListItemsQuery;", "Example.Reads")]
    public void Default_or_partial_namespace_applies_to_messages_and_separate_host(string source, string expected)
    {
        var partial = new File(source, "Feature.cs");
        var result = Messages(partial, flags: "Queries").RunGenerators(Compilation).GetRunResult();
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedTrees, tree => tree.ToString().Contains("namespace " + expected + ";"));
        result = Messages(partial, flags: "Endpoints").RunGenerators(Compilation).GetRunResult();
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedTrees, tree => tree.ToString().Contains($"global::{expected}.ListItemsQuery"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("Duration")]
    public void Invalid_user_cache_duration_is_diagnosed(string value)
    {
        var source = $"namespace Sales; [OpenApiCacheForUser(Seconds = {value})] partial record ListItemsQuery;";
        var result = Messages(new File(source, "Feature.cs")).RunGenerators(Compilation).GetRunResult();
        Assert.Equal("OAM005", Assert.Single(result.Diagnostics).Id);
    }

    [Fact]
    public void Adding_moving_and_removing_a_command_partial_updates_its_identity()
    {
        var file = new File("", "Feature.cs");
        var driver = Messages(file, Spec.Replace("    get:", "    post:"));
        foreach (var ns in new[] { "Example.Commands", "Sales", "Sales.Orders", "Example.Commands" })
        {
            var replacement = new File(ns == "Example.Commands" ? "" : $"namespace {ns}; partial record ListItemsCommand;", file.Path);
            driver = driver.ReplaceAdditionalText(file, replacement).RunGenerators(Compilation);
            file = replacement;
            var result = driver.GetRunResult();
            Assert.Empty(result.Diagnostics);
            Assert.Contains(result.GeneratedTrees, tree => tree.ToString().Contains($"namespace {ns};"));
            Assert.Contains(result.GeneratedTrees, tree => tree.ToString().Contains($"global::{ns}.ListItemsCommand"));
        }
    }

    [Theory]
    [InlineData("partial record ListItemsQuery;")]
    [InlineData("namespace A { partial record ListItemsQuery; } namespace B { partial record ListItemsQuery; }")]
    public void Ambiguous_or_global_namespace_reports_the_operation(string source)
    {
        var result = Messages(new File(source, "Feature.cs")).RunGenerators(Compilation).GetRunResult();
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("OAM005", diagnostic.Id);
        Assert.Contains("ListItemsQuery", diagnostic.GetMessage());
    }
}
