using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    [Theory]
    [InlineData("Inventory|", "", true)]
    [InlineData("Inventory|Shop", "", true)]
    [InlineData("Inventory|Other", "", false)]
    [InlineData("inventory|", "", false)]
    [InlineData("Inventory|", "ListItems|||||false", false)]
    [InlineData("Other|", "ListItems|||||true", true)]
    public void Uuid_tag_defaults_respect_document_and_explicit_operation(string tags, string operations, bool constrained)
    {
        var spec = Spec.Replace("/items:", "/items/{id}/{category}:")
            .Replace("operationId: ListItems", """
                operationId: ListItems
                      tags: [Public, Inventory]
                      parameters:
                        - {in: path, name: id, required: true, schema: {type: string, format: uuid}}
                        - {in: path, name: category, required: true, schema: {type: string}}
                """);
        var result = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()], [new File(spec)],
            optionsProvider: new Config("Models,Queries,Endpoints", new()
            {
                ["build_metadata.AdditionalFiles.OamUuidRouteTags"] = tags,
                ["build_metadata.AdditionalFiles.OamOperations"] = operations
            })).RunGenerators(Compilation).GetRunResult().Results.Single();
        Assert.Empty(result.Diagnostics);
        var segment = constrained ? "{id:guid}" : "{id}";
        Assert.Contains(result.GeneratedSources, f => f.SourceText.ToString().Contains("/items/" + segment + "/{category}"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Deferred_dispatch_is_scoped_to_the_partial_class_and_tracks_removal(bool format)
    {
        GeneratorDriver driver = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()], [new File(Spec)],
            optionsProvider: new Config("Models,Queries,Endpoints", new()
            {
                ["build_property.OpenApiMediatorDeferEndpoints"] = "true",
                ["build_property.OpenApiMediatorFormatGeneratedCode"] = format.ToString()
            }));
        string Emit(string ns)
        {
            var tree = CSharpSyntaxTree.ParseText($$"""
                namespace {{ns}};
                internal static partial class ListItemsQueryEndpoint
                {
                    private static partial ValueTask<long[]> DispatchAsync(ListItemsQuery message, HttpContext http, ISender sender, CancellationToken ct) => default;
                }
                """);
            driver = driver.RunGenerators(Compilation.AddSyntaxTrees(tree));
            var result = driver.GetRunResult().Results.Single();
            Assert.Empty(result.Diagnostics);
            return Assert.Single(result.GeneratedSources, f => f.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        }

        var original = Emit("Other.Endpoints");
        Assert.Contains("await sender.Send(message, ct)", original);
        var customized = Emit("Example.Shop.Endpoints");
        Assert.Contains("await DispatchAsync(message, http, sender, ct)", customized);
        Assert.Contains("partial ValueTask<long[]> DispatchAsync", customized);
        Assert.DoesNotContain("sender.Send(", customized);
        Assert.Equal(original, Emit("Other.Endpoints"));
    }

    private const string Resources = """
        openapi: 3.1.0
        info: {title: Shop, version: '1'}
        x-openapi-mediator: {authorization: {policy: Readers}}
        paths:
          /items/{itemId}:
            parameters:
              - {in: path, name: itemId, required: true, schema: {type: string, format: uuid}}
            get:
              operationId: GetItem
              tags: [Items]
              responses:
                '200': {description: Item, content: {application/json: {schema: {$ref: '#/components/schemas/Item'}}}}
          /items/import:
            post:
              operationId: ImportItem
              tags: [Items]
              responses:
                '201':
                  description: Created
                  headers: {Location: {required: true, schema: {type: string}}}
                  content: {application/json: {schema: {$ref: '#/components/schemas/Item'}}}
          /items/{itemId}/actions/{action}:
            post:
              operationId: RunAction
              tags: [Items]
              parameters:
                - {in: path, name: itemId, required: true, schema: {type: string, format: uuid}}
                - {in: path, name: action, required: true, schema: {type: string}}
              responses:
                '200':
                  description: Done
                  headers: {Location: {required: true, schema: {type: string}}}
                  content: {application/json: {schema: {type: object, required: [item], properties: {item: {$ref: '#/components/schemas/Item'}}}}}
        components:
          schemas:
            Item: {type: object, required: [id], properties: {id: {type: string, format: uuid}}}
        """;

    [Fact]
    public void Vendor_json_infers_collection_location_and_keeps_the_declared_media_type()
    {
        var spec = Spec.Replace("get:", "post:").Replace("'200'", "'201'")
            .Replace("application/json", "application/vnd.shop.item+json")
            .Replace("description: Items", "description: Items\n          headers: {Location: {required: true, schema: {type: string}}}")
            .Replace("{type: array, items: {type: integer}}", "{type: object, required: [id], properties: {id: {type: integer}}}");
        var result = Apply(spec, "", infer: "true");
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, f => f.HintName.EndsWith("CommandEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("application/vnd.shop.item+json", source);
        Assert.Contains("result.Id", source);
        Assert.Contains("Headers.Location", source);
    }

    [Fact]
    public void Related_routes_require_matching_tags_and_named_payloads()
    {
        var result = Apply(Resources, "", infer: "true");
        Assert.Empty(result.Diagnostics);
        var create = Assert.Single(result.GeneratedSources, f => f.HintName.EndsWith("ImportItemCommandEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("TypedResults.Created", create);
        Assert.Contains("result.Id", create);
        Assert.DoesNotContain("\"/import\"", create);
        var action = Assert.Single(result.GeneratedSources, f => f.HintName.EndsWith("RunActionCommandEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("Headers.Location = \"/items\"", action);
        Assert.Contains("Convert.ToString(boundItemId", action);
        var other = Apply(Resources.ReplaceLineEndings("\n").Replace("GetItem\n      tags: [Items]", "GetItem\n      tags: [Other]"), "", infer: "true");
        Assert.Empty(other.Diagnostics);
        Assert.Contains(other.GeneratedSources, f => f.SourceText.ToString().Contains("\"/import\""));
    }

    [Fact]
    public void Accepted_retry_reuses_collection_only_for_the_same_acknowledgement()
    {
        var spec = Resources.ReplaceLineEndings("\n").Replace("/items/import:", "/items:").Replace("'201':", "'202':")
            .Replace("/actions/{action}:", "/retry:").Replace("        - {in: path, name: action, required: true, schema: {type: string}}", "")
            .Replace("'200':\n          description: Done", "'202':\n          description: Done")
            .Replace("{type: object, required: [item], properties: {item: {$ref: '#/components/schemas/Item'}}}", "{$ref: '#/components/schemas/Item'}");
        var result = Apply(spec, "", infer: "true");
        Assert.Empty(result.Diagnostics);
        var action = Assert.Single(result.GeneratedSources, f => f.HintName.EndsWith("RunActionCommandEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("TypedResults.Accepted", action);
        Assert.Contains("result.Id", action);
        Assert.DoesNotContain("\"/retry\"", action);
    }
}
