using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    private static GeneratorDriver ConventionsDriver(File conventions, bool conflict = false)
    {
        var spec = Spec.Replace("{type: array, items: {type: integer}}", "{$ref: '#/components/schemas/Shared.Item'}")
            .Replace("operationId: ListItems", "operationId: ListItems\n      tags: [Inventory]") +
            "\ncomponents:\n  schemas:\n    Shared.Item:\n      type: object\n      properties:\n        name: {type: string, minLength: 1}";
        var other = spec.Replace("/items:", "/stock:").Replace("ListItems", "GetStock");
        if (conflict) other = other.Replace("minLength: 1", "minLength: 2");
        return CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(spec), new File(other, "second-store.yaml"), conventions],
            optionsProvider: new Config("Models,Queries"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Assembly_attributes_share_models_and_preserve_conflict_checks(bool conflict)
    {
        var file = new File("""
            using AutoStack.OpenAPIMediator;
            [assembly: OpenApiSchemaNamespace("Shared", "Example.Shared")]
            [assembly: OpenApiMessageNamespace("Other", "Inventory", Document = "Shop", Queries = "Custom.Reads")]
            """, "OpenApiMediator.cs");
        var result = ConventionsDriver(file, conflict).RunGenerators(Compilation).GetRunResult().Results.Single();
        if (conflict) Assert.Equal("OAM201", Assert.Single(result.Diagnostics).Id);
        else Assert.Empty(result.Diagnostics);
        Assert.Single(result.GeneratedSources, f => f.HintName == "SharedModel.Example.Shared.SharedItem.g.cs");
        Assert.Single(result.GeneratedSources, f => f.SourceText.ToString().Contains("namespace Custom.Reads"));
    }

    [Fact]
    public void Editing_or_removing_an_attribute_file_invalidates_early_output()
    {
        var file = new File("[assembly: OpenApiSchemaNamespace(\"Shared\", \"Example.Before\")]", "OpenApiMediator.cs");
        var driver = ConventionsDriver(file).RunGenerators(Compilation);
        var edited = new File("[assembly: OpenApiSchemaNamespace(\"Shared\", \"Example.After\")]", file.Path);
        driver = driver.ReplaceAdditionalText(file, edited).RunGenerators(Compilation);
        var result = driver.GetRunResult().Results.Single();
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, f => f.HintName == "SharedModel.Example.After.SharedItem.g.cs");
        Assert.DoesNotContain(result.GeneratedSources, f => f.SourceText.ToString().Contains("Example.Before"));
        result = driver.RemoveAdditionalTexts([edited]).RunGenerators(Compilation).GetRunResult().Results.Single();
        Assert.DoesNotContain(result.GeneratedSources, f => f.HintName.Contains("SharedModel.") || f.HintName.Contains("Attributes.g.cs"));
    }

    [Theory]
    [InlineData("[assembly: OpenApiSchemaNamespace(Prefix, \"Example.Shared\")]")]
    [InlineData("[assembly: OpenApiUuidRouteTags(\"Foo|Bar\")]")]
    [InlineData("[assembly: OpenApiMiddlewareRequestHeaders(\"\")]")]
    [InlineData("#if DEBUG\n[assembly: OpenApiUuidRouteTags(\"Items\")]\n#endif")]
    public void Unsupported_conventions_point_at_the_configuration_file(string source)
    {
        var file = new File(source, "OpenApiMediator.cs");
        var error = Assert.Single(ConventionsDriver(file).RunGenerators(Compilation).GetRunResult().Diagnostics);
        Assert.Equal("OAM005", error.Id);
        Assert.Equal(file.Path, error.Location.GetLineSpan().Path);
    }
}
