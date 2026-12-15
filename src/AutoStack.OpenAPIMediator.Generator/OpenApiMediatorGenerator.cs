global using System.Collections.Immutable;
global using AutoStack.OpenAPIMediator.Core;
global using Microsoft.CodeAnalysis;
global using Microsoft.CodeAnalysis.CSharp;
global using Microsoft.OpenApi;
global using static AutoStack.OpenAPIMediator.Generator.Syntax.Code;

using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using System.Text;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator;

[Generator(LanguageNames.CSharp)]
public sealed class OpenApiMediatorGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var jwtBearer = context.CompilationProvider.Select(static (compilation, _) =>
            compilation.GetTypeByMetadataName("Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerOptions") != null);
        var inputs = context.AdditionalTextsProvider.Combine(context.AnalyzerConfigOptionsProvider)
            .Select(static (pair, ct) => Read(pair.Left, pair.Right, ct))
            .Where(static input => input != null).Select(static (input, _) => input!);
        var references = inputs.Collect();
        var documents = inputs.Where(static i => !i.Reference).Combine(references)
            .Select(static (pair, ct) => Bundle(pair.Left, pair.Right, ct))
            .Select(static (input, ct) => Generate(input, ct))
            .WithTrackingName("OpenApiDocuments");

        // A collision is reported by the claim check below. Never call AddSource twice for one hint.
        var files = documents.Collect().SelectMany(static (docs, _) => docs.SelectMany(d => d.Files)
            .GroupBy(f => f.Hint, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToImmutableArray())
            .WithTrackingName("OpenApiArtifacts");
        // The framework generators must see endpoint mappings and JsonSerializerContext
        // declarations in their input compilation. Only JWT registration needs symbols.
#pragma warning disable RSEXPERIMENTAL007
        context.RegisterPreCompilationSourceOutput(files.Where(static f => !f.RequiresJwt), static (output, file) =>
            output.AddSource(file.Hint, Format(file, output.CancellationToken)));
#pragma warning restore RSEXPERIMENTAL007
        context.RegisterSourceOutput(files.Where(static f => f.RequiresJwt).Combine(jwtBearer), static (output, pair) =>
        {
            if (pair.Right) output.AddSource(pair.Left.Hint, Format(pair.Left, output.CancellationToken));
        });
        context.RegisterSourceOutput(documents, static (output, doc) =>
        {
            foreach (var diagnostic in doc.Diagnostics) output.ReportDiagnostic(diagnostic);
        });
        context.RegisterSourceOutput(documents.Select(static (doc, _) => doc.Claims).Collect(),
            static (output, sets) =>
            {
                var seen = new HashSet<(int, string)>();
                foreach (var claim in sets.SelectMany(x => x))
                    if (!seen.Add((claim.Id, claim.Name)))
                        output.ReportDiagnostic(Issue(claim.Id, $"Duplicate '{claim.Name}'.", claim.Location));
            });
    }

    // Formatting is expensive. Let incremental equality discard unchanged files first.
    private static SourceText Format(Artifact artifact, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var unit = SyntaxFactory.ParseCompilationUnit(artifact.Text);
        return SourceText.From(unit.NormalizeWhitespace(eol: "\n").ToFullString() + "\n", Encoding.UTF8);
    }

    private static Input? Read(AdditionalText file, AnalyzerConfigOptionsProvider config, CancellationToken ct)
    {
        var options = config.GetOptions(file);
        string Get(string key) => options.TryGetValue("build_metadata.AdditionalFiles.Oam" + key, out var value)
            ? value.Trim() : "";
        var reference = Get("Reference") == "true";
        if (!reference && Get("Document") != "true" || config.GlobalOptions.TryGetValue("build_property.OpenApiMediatorEnabled",
            out var enabled) && string.Equals(enabled, "false", StringComparison.OrdinalIgnoreCase)) return null;
        config.GlobalOptions.TryGetValue("build_property._OpenApiMediatorOutputs", out var flags);
        return new(file.Path, file.GetText(ct)?.ToString() ?? "", Get("Name"), Get("Namespace"), Get("RoutePrefix"), flags ?? "", reference);
    }

    private static Input Bundle(Input input, ImmutableArray<Input> files, CancellationToken ct)
    {
        if (files.Length == 1 || !input.Text.Contains("$ref") && !input.Text.Contains("$dynamicRef")) return input;
        try
        {
            var json = ReferenceBundle.Resolve(input.Path, input.Text,
                files.Where(f => f != input).Select(f => new KeyValuePair<string, string>(f.Path, f.Text)), ct);
            return input with { Json = json };
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            return input with { Error = e.Message };
        }
    }

    private static Generation Generate(Input input, CancellationToken ct)
    {
        var run = new DocumentPipeline(input, ct);
        try
        {
            run.Execute();
        }
        catch (ContractError error)
        {
            run.Report(error.Id, error.Message, error.Anchor);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            run.Report(1, $"Cannot read document ({error.GetType().Name}): {error.Message}");
        }
        return run.Complete();
    }
}

internal sealed record Input(string Path, string Text, string Name, string Namespace, string Prefix, string Flags, bool Reference = false, string? Json = null, string? Error = null);
internal sealed record Artifact(string Hint, string Text, bool RequiresJwt = false);
internal sealed record Claim(int Id, string Name, Location Location);
internal sealed record Generation(ImmutableArray<Artifact> Files, ImmutableArray<Diagnostic> Diagnostics, ImmutableArray<Claim> Claims);
internal sealed class ContractError(int id, string message, string? anchor = null) : Exception(message)
{
    internal int Id => id;
    internal string? Anchor => anchor;
}
