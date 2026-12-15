using System.Text;
using AutoStack.OpenAPIMediator.Core;
using AutoStack.OpenAPIMediator.Generator;
using BenchmarkDotNet.Attributes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace AutoStack.OpenAPIMediator.Benchmarks;

[MemoryDiagnoser]
public class GeneratorBenchmarks
{
    [Params(10, 100, 500, 1000)] public int Operations { get; set; }
    private string document = "";
    private readonly Compilation compilation = CSharpCompilation.Create("Consumer");
    private GeneratorDriver driver = null!;
    private GeneratorDriver cached = null!;
    private GeneratorDriver edited = null!;

    [GlobalSetup]
    public void Setup()
    {
        var yaml = new StringBuilder("""
            openapi: 3.1.0
            info: { title: Benchmark, version: '1' }
            security: []
            paths:
            """).AppendLine();
        for (int i = 0; i < Operations; i++)
            yaml.AppendLine($$"""
                  /items{{i}}:
                    get:
                      operationId: List{{i}}
                      parameters:
                        - { name: count, in: query, schema: { type: integer, minimum: 1 } }
                      responses:
                        '200':
                          description: Example
                          content:
                            application/json:
                              schema: { type: array, items: { type: string } }
                """);
        document = yaml.ToString();
        var file = new Document(document);
        driver = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [file], optionsProvider: new Config());
        cached = driver.RunGenerators(compilation);
        var result = cached.GetRunResult();
        // Each operation emits a query and endpoint. The document also has registration and JSON roots.
        if (result.GeneratedTrees.Length != Operations * 2 + 2 || !result.Diagnostics.IsEmpty)
            throw new InvalidOperationException($"Unexpected {result.GeneratedTrees.Length} files. " + string.Join("\n", result.Diagnostics));
        edited = cached.ReplaceAdditionalText(file, new Document(document.Replace("List0", "Edited")));
        var original = result.GeneratedTrees.ToDictionary(t => t.FilePath, t => t.GetText().ToString());
        var changes = edited.RunGenerators(compilation).GetRunResult().GeneratedTrees
            .Count(t => !original.TryGetValue(t.FilePath, out var old) || old != t.GetText().ToString());
        if (changes != 3) throw new InvalidOperationException($"One rename changed {changes} files.");
        Console.WriteLine($"{Operations} operations, {original.Count} files, {original.Values.Sum(Encoding.UTF8.GetByteCount)} bytes, {changes} changed or new");
    }

    [Benchmark] public object Parse() => ContractParser.Parse(document, "bench.yaml");
    [Benchmark] public GeneratorDriver Generate() => driver.RunGenerators(compilation);
    [Benchmark] public GeneratorDriver Cached() => cached.RunGenerators(compilation);
    [Benchmark] public GeneratorDriver EditOperation() => edited.RunGenerators(compilation);

    private sealed class Document(string yaml) : AdditionalText
    {
        private readonly SourceText text = SourceText.From(yaml, Encoding.UTF8);
        public override string Path => "bench.yaml";
        public override SourceText GetText(CancellationToken cancellationToken = default) => text;
    }

    private sealed class Config : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Settings();
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;
    }

    private sealed class Settings : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            value = key switch
            {
                "build_metadata.AdditionalFiles.OamDocument" => "true",
                "build_metadata.AdditionalFiles.OamName" => "Fixture",
                "build_metadata.AdditionalFiles.OamNamespace" => "Benchmark",
                "build_property._OpenApiMediatorOutputs" => "Models,Queries,Endpoints",
                _ => ""
            };
            return value.Length != 0;
        }
    }
}
