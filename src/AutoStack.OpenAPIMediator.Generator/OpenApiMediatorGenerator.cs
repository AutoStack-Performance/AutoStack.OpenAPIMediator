global using System.Collections.Immutable;
global using AutoStack.OpenAPIMediator.Core;
global using Microsoft.CodeAnalysis;
global using Microsoft.CodeAnalysis.CSharp;
global using Microsoft.OpenApi;
global using static AutoStack.OpenAPIMediator.Generator.Syntax.Code;

using AutoStack.OpenAPIMediator.Generator.Emitters.Mediator;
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
        var conventions = context.AdditionalTextsProvider.Where(AssemblyConventions.IsConfiguration)
            .Select(static (file, ct) => AssemblyConventions.Read(file, ct));
        context.RegisterSourceOutput(conventions, static (output, settings) =>
        {
            foreach (var diagnostic in settings.Diagnostics) output.ReportDiagnostic(diagnostic);
        });
        var configuration = conventions.Collect();
        var inputs = context.AdditionalTextsProvider.Where(static file => !AssemblyConventions.IsConfiguration(file))
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Select(static (pair, ct) => Read(pair.Left, pair.Right, ct))
            .Where(static input => input != null).Select(static (input, _) => input!);
        var references = inputs.Collect();
        var partials = MessagePartial.Discover(context);
        var documents = inputs.Where(static i => !i.Reference).Combine(references)
            .Select(static (pair, ct) => Bundle(pair.Left, pair.Right, ct))
            .Combine(configuration)
            .Select(static (pair, _) => pair.Right.Aggregate(pair.Left, static (input, settings) => settings.Apply(input)))
            .Combine(partials)
            .Select(static (pair, ct) => Generate(pair.Left with { Partials = pair.Right }, ct))
            .WithTrackingName("OpenApiDocuments");

        // A collision is reported by the claim check below. Never call AddSource twice for one hint.
        var files = documents.Collect().SelectMany(static (docs, _) => docs.SelectMany(d => d.Files)
            .GroupBy(f => f.Hint, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToImmutableArray())
            .WithTrackingName("OpenApiArtifacts");
        // Always expose serialization roots and messages to downstream generators.
        // Managed hosts can opt out of downstream endpoint discovery.
#pragma warning disable RSEXPERIMENTAL007
        context.RegisterPreCompilationSourceOutput(configuration.Select(static (settings, _) => settings.Length != 0),
            static (output, enabled) =>
            {
                if (enabled) output.AddSource("OpenApiMediator.Attributes.g.cs", SourceText.From(AssemblyConventions.Definitions, Encoding.UTF8));
            });
        context.RegisterPreCompilationSourceOutput(files.Where(static f => !f.RequiresJwt && !f.Deferred), static (output, file) =>
            output.AddSource(file.Hint, Format(file, output.CancellationToken)));
#pragma warning restore RSEXPERIMENTAL007
        var dispatchHooks = DispatchHook.Discover(context);
        var deferred = files.Where(static f => f.Deferred).Combine(dispatchHooks)
            .Select(static (pair, ct) => DispatchHook.Bind(pair.Left, pair.Right, ct));
        context.RegisterSourceOutput(deferred, static (output, file) =>
            output.AddSource(file.Hint, Format(file, output.CancellationToken)));
        context.RegisterSourceOutput(files.Where(static f => f.RequiresJwt).Combine(jwtBearer), static (output, pair) =>
        {
            if (pair.Right) output.AddSource(pair.Left.Hint, Format(pair.Left, output.CancellationToken));
        });
        context.RegisterSourceOutput(documents, static (output, doc) =>
        {
            foreach (var diagnostic in doc.Diagnostics) output.ReportDiagnostic(diagnostic);
        });
        var externals = documents.SelectMany(static (doc, _) => doc.Externals);
        context.RegisterSourceOutput(externals.Combine(context.CompilationProvider),
            static (output, pair) => pair.Left.Validate(output, pair.Right));
        context.RegisterSourceOutput(documents.Select(static (doc, _) => doc.Claims).Collect(),
            static (output, sets) =>
            {
                var seen = new Dictionary<(int, string), Claim>();
                foreach (var claim in sets.SelectMany(x => x))
                {
                    var key = (claim.Id, claim.Name);
                    if (!seen.TryGetValue(key, out var previous)) seen.Add(key, claim);
                    else if (claim.Shape == null || claim.Shape != previous.Shape)
                        output.ReportDiagnostic(Issue(claim.Id, $"Duplicate '{claim.Name}'. First declared in {previous.Location.GetLineSpan().Path}.", claim.Location));
                }
            });
    }

    // Formatting is expensive. Let incremental equality discard unchanged files first.
    private static SourceText Format(Artifact artifact, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!artifact.Format) return SourceText.From(artifact.Text + "\n", Encoding.UTF8);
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
        config.GlobalOptions.TryGetValue("build_property.OpenApiMediatorFormatGeneratedCode", out var format);
        config.GlobalOptions.TryGetValue("build_property.OpenApiMediatorDeferEndpoints", out var defer);
        bool Enabled(string key) => config.GlobalOptions.TryGetValue("build_property." + key, out var value)
            && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        return new(file.Path, file.GetText(ct)?.ToString() ?? "", Get("Name"), Get("Namespace"), Get("RoutePrefix"), flags ?? "", reference,
            EndpointNamePrefix: Get("EndpointNamePrefix"), RequestHeaders: Get("RequestHeaders"),
            ResponseHeaders: Get("ResponseHeaders"), Namespaces: Get("Namespaces"), UuidRouteTags: Get("UuidRouteTags"), Operations: Get("Operations"),
            Schemas: Get("Schemas"), Types: Get("Types"), Messages: Get("Messages"),
            InferApplicationResults: Get("InferApplicationResults"),
            RejectUnexpectedBody: Get("RejectUnexpectedBody"), FormatGeneratedCode: format?.Trim() ?? "",
            DeferEndpoints: defer?.Trim() ?? "", RequiresEarlyEndpoints: Enabled("PublishAot") || Enabled("EnableRequestDelegateGenerator"));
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

internal sealed record Input(string Path, string Text, string Name, string Namespace, string Prefix, string Flags,
    bool Reference = false, string? Json = null, string? Error = null, string EndpointNamePrefix = "",
    string RequestHeaders = "", string ResponseHeaders = "", string Namespaces = "", string Operations = "", string Schemas = "",
    string Types = "", string Messages = "", string RejectUnexpectedBody = "", string FormatGeneratedCode = "",
    string DeferEndpoints = "", bool RequiresEarlyEndpoints = false, string InferApplicationResults = "", string UuidRouteTags = "", string Partials = "");
internal sealed record Artifact(string Hint, string Text, bool RequiresJwt = false, bool Format = true, bool Deferred = false, DispatchHook? Dispatch = null);
internal sealed record Claim(int Id, string Name, Location Location, string? Shape = null);
internal sealed record Generation(ImmutableArray<Artifact> Files, ImmutableArray<Diagnostic> Diagnostics, ImmutableArray<Claim> Claims,
    ImmutableArray<ExternalModel> Externals);
internal sealed class ContractError(int id, string message, string? anchor = null) : Exception(message)
{
    internal int Id => id;
    internal string? Anchor => anchor;
}
