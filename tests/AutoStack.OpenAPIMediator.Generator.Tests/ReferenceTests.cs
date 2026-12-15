using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    private static File Linked(string path) => new(Spec.Replace("{type: array, items: {type: integer}}",
        "{$ref: '" + path + "'}"));

    [Theory]
    [InlineData("3.0.3")]
    [InlineData("3.1.0")]
    [InlineData("3.2.0")]
    public void Resolves_nested_relative_references_and_tracks_edits(string version)
    {
        var root = new File(Linked("refs/types.yaml#/a~1b~0c").GetText().ToString().Replace("3.1.0", version));
        var model = new File("""{"type":"integer"}""", "refs/child.json");
        var driver = Driver("Models,Queries", root, new File("""
            a/b~c:
              type: object
              properties:
                number: { $ref: "./dir/../child.json" }
            """, "refs/types.yaml"), model);
        Assert.Empty(driver.GetRunResult().Diagnostics);
        var changed = driver.ReplaceAdditionalText(model, new File("""{"type":"string"}""", model.Path)).RunGenerators(Compilation);
        Assert.Empty(changed.GetRunResult().Diagnostics);
        Assert.NotEqual(string.Join("", driver.GetRunResult().GeneratedTrees.Select(t => t.ToString())),
            string.Join("", changed.GetRunResult().GeneratedTrees.Select(t => t.ToString())));
        Assert.Contains(driver.RemoveAdditionalTexts([model]).RunGenerators(Compilation).GetRunResult().Diagnostics,
            d => d.Id == "OAM004");
    }

    [Theory]
    [InlineData("refs/missing.yaml")]
    [InlineData("refs/other.json#/absent")]
    [InlineData("https://invalid.example/file.json")]
    [InlineData("/root.json")]
    [InlineData("file:///other.json")]
    [InlineData("refs/other.json#bad")]
    [InlineData("refs/bad.json")]
    public void Invalid_imports_do_not_emit_partial_sources(string path)
    {
        var run = Driver("Models,Queries", Linked(path), new File("{}", "refs/other.json"),
            new File("{", "refs/bad.json")).GetRunResult();
        Assert.Equal("OAM004", Assert.Single(run.Diagnostics).Id);
        Assert.Empty(run.GeneratedTrees);
    }

    [Fact]
    public void Circular_path_import_reports_a_diagnostic()
    {
        var run = Driver("Queries", new File("""
            openapi: 3.1.0
            info: {title: Recursive, version: '1'}
            paths:
              /path: {$ref: 'refs/path.yaml'}
            """), new File("$ref: path.yaml", "refs/path.yaml")).GetRunResult();
        Assert.Contains("Circular", Assert.Single(run.Diagnostics).GetMessage());
    }
}
