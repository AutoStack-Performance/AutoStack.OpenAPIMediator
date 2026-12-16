using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    private const string Spec = """
        openapi: 3.1.0
        info: {title: Shop, version: '1'}
        x-openapi-mediator: {authorization: {policy: Readers}}
        paths:
          /items:
            get:
              operationId: ListItems
              responses:
                '200':
                  description: Items
                  content:
                    application/json:
                      schema: {type: array, items: {type: integer}}
        """;

    private sealed class File(string value, string path = "shop.yaml") : AdditionalText
    {
        public override string Path => path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(value, Encoding.UTF8);
    }

    private sealed class Options(string flags, bool reference = false, Dictionary<string, string>? metadata = null,
        string document = "Shop") : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            value = key switch
            {
                "build_metadata.AdditionalFiles.OamDocument" => reference ? "" : "true",
                "build_metadata.AdditionalFiles.OamReference" => reference ? "true" : "",
                "build_metadata.AdditionalFiles.OamName" => document,
                "build_metadata.AdditionalFiles.OamNamespace" => "Example." + document,
                "build_property._OpenApiMediatorOutputs" => flags,
                _ => metadata?.GetValueOrDefault(key) ?? ""
            };
            return value.Length > 0;
        }
    }

    private sealed class Config(string flags, Dictionary<string, string>? metadata = null) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options(flags, metadata: metadata);
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => textFile.Path.StartsWith("refs/") ? new Options(flags, true)
            : textFile.Path == "second-store.yaml" ? new Options(flags, metadata: metadata, document: "SecondStore") : GlobalOptions;
    }

    private static readonly Compilation Compilation = CSharpCompilation.Create("Test");

    [Theory]
    [InlineData("etag|Middleware||", false)]
    [InlineData("etag|Middleware||,ETag|Endpoint|Shop|ListItems", true)]
    public void Build_conventions_preserve_metadata_and_partition_header_ownership(string response, bool wrapped)
    {
        var spec = Spec.Replace("operationId: ListItems",
                "operationId: ListItems\n      tags: [Inventory]\n      parameters: [{in: header, name: If-None-Match, schema: {type: string}}]")
            .Replace("description: Items", "description: Items\n          headers: {ETag: {required: true, schema: {type: string}}}");
        var settings = new Config("Models,Queries,Endpoints", new()
        {
            ["build_metadata.AdditionalFiles.OamRequestHeaders"] = "if-none-match|Middleware||",
            ["build_metadata.AdditionalFiles.OamResponseHeaders"] = response,
            ["build_metadata.AdditionalFiles.OamEndpointNamePrefix"] = "Retail.",
            ["build_metadata.AdditionalFiles.OamNamespaces"] = "Inventory||Catalog.Reads|Shop"
        });
        var result = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(spec)], optionsProvider: settings).RunGenerators(Compilation).GetRunResult();
        Assert.Empty(result.Diagnostics);
        var sources = result.Results.Single().GeneratedSources;
        var message = Assert.Single(sources, f => f.HintName.EndsWith("ListItemsQuery.g.cs")).SourceText.ToString();
        Assert.Contains("namespace Catalog.Reads", message);
        Assert.DoesNotContain("IfNoneMatch", message);
        var endpoint = Assert.Single(sources, f => f.HintName.EndsWith("ListItemsQueryEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("Retail.ListItems", endpoint);
        Assert.Contains("Catalog.Reads.ListItemsQuery", endpoint);
        Assert.Contains("Configure(endpoint)", endpoint);
        Assert.Equal(wrapped, endpoint.Contains("Response.Headers"));
    }
    private static GeneratorDriver Driver(string flags, params AdditionalText[] files) =>
        CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            files, optionsProvider: new Config(flags), driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, true))
        .RunGenerators(Compilation);

    private static GeneratorRunResult Generate(string spec, string flags = "Models,Commands,Queries,Endpoints")
    {
        var result = Driver(flags, new File(spec)).GetRunResult().Results.Single();
        Assert.Null(result.Exception);
        return result;
    }

    [Theory]
    [InlineData("3.1.0")]
    [InlineData("3.0.3")]
    public void Generates_typed_cancellable_queries_and_explicit_policy(string version)
    {
        var result = Generate(Spec.Replace("3.1.0", version));
        Assert.Empty(result.Diagnostics);
        var text = string.Join("\n", result.GeneratedSources.Select(s => s.SourceText.ToString()));
        Assert.Contains("sealed partial record ListItemsQuery : global::Mediator.IQuery<long[]>", text);
        Assert.Contains("RequireAuthorization(\"Readers\")", text);
        Assert.Contains("await sender.Send(message, ct)", text);
        Assert.Contains("MapShopEndpoints", text);
        Assert.Contains("OpenApiMediator.Message", text);
    }

    [Theory]
    [InlineData("operationId: ListItems", "summary: Unnamed", "OAM100")]
    [InlineData("authorization", "typo", "OAM006")]
    [InlineData("authorization: {policy: Readers}", "routePrefix: /api", "OAM107")]
    [InlineData("policy: Readers", "policy: Readers, anonymous: true", "OAM108")]
    [InlineData("type: integer", "type: string, format: binary", "OAM200")]
    [InlineData("type: integer", "oneOf: [{type: string}, {type: string}]", "OAM203")]
    [InlineData("type: integer", "type: string, minLength: 5, maxLength: 2", "OAM206")]
    public void Contract_errors_are_located_and_do_not_emit_partial_code(string old, string replacement, string expected)
    {
        var result = Generate(Spec.Replace(old, replacement));
        Assert.Empty(result.GeneratedSources);
        var error = Assert.Single(result.Diagnostics, d => d.Id == expected);
        Assert.Equal("shop.yaml", error.Location.GetLineSpan().Path);
    }

    [Fact]
    public void Skipped_operations_need_neither_policy_nor_supported_body()
    {
        var result = Generate(Spec.Replace("authorization: {policy: Readers}", "routePrefix: /api")
            .Replace("operationId: ListItems", "x-openapi-mediator: {generate: false}")
            .Replace("type: integer", "type: string, format: binary"));
        Assert.Equal("OAM113", Assert.Single(result.Diagnostics).Id);
        Assert.EndsWith("Registration.g.cs", Assert.Single(result.GeneratedSources).HintName);
    }

    [Fact]
    public void Colliding_documents_report_diagnostics_without_crashing_the_driver()
    {
        var result = Driver("Endpoints", new File(Spec), new File(Spec, "other.yaml")).GetRunResult().Results.Single();
        Assert.Null(result.Exception);
        Assert.Contains(result.Diagnostics, d => d.Id == "OAM007");
        Assert.Contains(result.Diagnostics, d => d.Id == "OAM103");
    }

    [Fact]
    public void Unrelated_edits_are_cached_and_replacement_removes_stale_artifacts()
    {
        var file = new File(Spec);
        var driver = Driver("Queries", file);
        var cached = driver.RunGenerators(Compilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("class Other {}")));
        var run = cached.GetRunResult().Results.Single();
        Assert.Equal(IncrementalStepRunReason.Cached, run.TrackedSteps["OpenApiDocuments"].Single().Outputs.Single().Reason);
        var changed = cached.ReplaceAdditionalText(file, new File(Spec.Replace("ListItems", "ListProducts")))
            .RunGenerators(Compilation).GetRunResult().Results.Single();
        Assert.Contains("ListProductsQuery", Assert.Single(changed.GeneratedSources).HintName);
    }
}
