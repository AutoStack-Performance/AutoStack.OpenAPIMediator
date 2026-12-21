using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.Text;

namespace AutoStack.OpenAPIMediator.Generator.Pipeline;

// One short-lived session per AdditionalFile. No shared mutable state or graph in incremental outputs.
internal sealed class DocumentPipeline(Input input, CancellationToken ct)
{
    private readonly SourceText text = SourceText.From(input.Text);
    private readonly List<Diagnostic> diagnostics = [];
    private readonly List<Artifact> files = [];
    private bool format = true;
    internal bool DeferEndpoints { get; private set; }
    private readonly List<Claim> claims = [];
    private readonly Dictionary<string, string?> messageClaims = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, bool), ExternalModel> externals = new();
    internal void External(string id, string type, IOpenApiSchema schema, bool inputModel)
    {
        if (!externals.ContainsKey((id, inputModel)))
            externals.Add((id, inputModel), new(id, type, Locate(id), schema, inputModel));
    }
    private readonly HashSet<string> hints = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> outputs = new(StringComparer.OrdinalIgnoreCase);
    private string? anchor;
    private JsonObject? sourceDocument;
    internal JsonObject SourceDocument => sourceDocument ??= input.Json == null
        ? ReferenceBundle.Source(input.Path, input.Text, ct) : JsonNode.Parse(input.Json)!.AsObject();
    internal bool Is32 { get; private set; }
    internal string Namespace => input.Namespace;
    internal string Name => input.Name;
    internal string EndpointNamePrefix => input.EndpointNamePrefix;
    internal bool RejectUnexpectedBody => string.Equals(input.RejectUnexpectedBody, "true", StringComparison.OrdinalIgnoreCase);
    internal BuildConventions Conventions { get; } = new(input);
    internal CancellationToken Cancellation => ct;
    internal bool Wants(string part) => outputs.Contains(part);

    internal Emitters.Serialization.JsonContextEmitter Json { get; } = new();
    internal Emitters.Authorization.AuthenticationEmitter Authentication { get; } = new();

    internal bool HasSchemePolicy => hints.Contains(Emitters.Authorization.SchemePolicyEmitter.Source.Hint);

    internal void IncludeSchemePolicy()
    {
        var source = Emitters.Authorization.SchemePolicyEmitter.Source;
        if (hints.Add(source.Hint)) files.Add(source with { Format = format });
    }

    internal void Execute()
    {
        if (input.FormatGeneratedCode.Length != 0 && !bool.TryParse(input.FormatGeneratedCode, out format))
            throw new ContractError(5, "OpenApiMediatorFormatGeneratedCode must be true or false.");
        if (input.DeferEndpoints.Length != 0)
        {
            if (!bool.TryParse(input.DeferEndpoints, out var defer))
                throw new ContractError(5, "OpenApiMediatorDeferEndpoints must be true or false.");
            DeferEndpoints = defer;
        }
        static bool Valid(string value) => SyntaxFacts.IsValidIdentifier(value) &&
            SyntaxFacts.GetKeywordKind(value) == SyntaxKind.None;
        if (!Valid(Name) || Namespace.Split('.').Any(s => !Valid(s)))
            throw new ContractError(5, "Specify a C# document name and namespace.");
        foreach (var flag in input.Flags.Split(',', ';'))
        {
            var output = flag.Trim();
            if (output is not ("Models" or "Commands" or "Queries" or "Endpoints" or "BindingMetadata" or "OpenApi" or "StaticOpenApi"))
                throw new ContractError(8, "Select Models, Commands, Queries, Endpoints, BindingMetadata, StaticOpenApi or OpenApi in OpenApiMediatorGenerate.");
            outputs.Add(output);
            if (output == "OpenApi") outputs.Add("BindingMetadata");
        }
        if (Wants("Endpoints") && DeferEndpoints && input.RequiresEarlyEndpoints)
            throw new ContractError(5, "Disable OpenApiMediatorDeferEndpoints when using Native AOT or the request delegate generator.");
        if ((Wants("BindingMetadata") || Wants("StaticOpenApi")) && !Wants("Endpoints"))
            throw new ContractError(8, "OpenAPI metadata requires Endpoints in the host project.");
        if (input.Error != null) throw new ContractError(4, input.Error, "$ref");
        var result = ContractParser.Parse(input.Json ?? input.Text, input.Json == null ? input.Path : "bundle.json", ct);
        if (result.Document is not { } document)
        {
            foreach (var error in result.Diagnostic!.Errors)
                Report(ReaderDiagnostic(error.Message),
                    error.Message, error.Pointer?.Split('/').Last());
            return;
        }
        Is32 = result.Diagnostic!.SpecificationVersion == OpenApiSpecVersion.OpenApi3_2;
        if (Is32) Emitters.Documentation.ContractMetadataEmitter.ValidateTags(document);
        new OpenApiWalker(new ReferenceCheck(ct)).Walk(document);
        Conventions.Validate();
        Claim(7, Name);
        var options = Options(document, "routePrefix", "authorization");
        var prefix = RoutePrefix(document, options);
        var models = new ModelPipeline(this);
        var endpoints = new List<string>();
        foreach (var op in OperationContext.Enumerate(document, ct).Concat(Emitters.Routing.HookEmitter.Receivers(document)))
        {
            anchor = op.Operation.OperationId ?? op.Path;
            try
            {
                var settings = Options(op.Operation, "name", "kind", "generate", "authorization", "route", "upload");
                if (settings["generate"]?.GetValue<bool>() == false)
                {
                    Report(113, $"Excluded {op.Method} {op.Path}.");
                    continue;
                }
                if (settings.ContainsKey("upload") && op.Operation.RequestBody == null)
                    throw new ContractError(105, "An upload mode requires a request body.");
                if (settings.ContainsKey("route") && document.Paths?.TryGetValue(op.Path, out var mapped) == true && ReferenceEquals(mapped, op.PathItem))
                    throw new ContractError(104, "Use route only for webhook receivers.");
                if (string.IsNullOrWhiteSpace(op.Operation.OperationId))
                    throw new ContractError(100, $"Supply operationId for {op.Method} {op.Path}.");
                if (!Is32 && op.Method.Method is not ("GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD" or "OPTIONS" or "TRACE"))
                    throw new ContractError(112, $"Unsupported method {op.Method}.");
                if (input.Prefix == "" && options["routePrefix"] == null &&
                    (op.PathItem.Servers?.Count > 0 || op.Operation.Servers?.Count > 0))
                    throw new ContractError(9, "Set a document RoutePrefix for operation-specific servers.");
                var route = Emitters.Routing.RouteEmitter.RelativePath(prefix, op.Path);
                Claim(101, EndpointNamePrefix + op.Operation.OperationId!);
                Claim(103, op.Method + " " + Regex.Replace((prefix + route).TrimEnd('/'), @"\{[^{}]+\}", "{}").ToLowerInvariant());
                var call = new OperationPipeline(this, models, op, settings, prefix, route);
                call.Execute();
                Emitters.Routing.HookEmitter.Callbacks(op, models);
                endpoints.Add(call.Message);
            }
            catch (ContractError error) { Report(error.Id, error.Message, error.Anchor); }
        }
        if (Wants("Endpoints"))
        {
            Register(document, prefix, endpoints);
            Authentication.Emit(this);
            if (Wants("BindingMetadata"))
                Emitters.Documentation.BindingMetadataEmitter.Emit(this, document, models);
            if (Wants("OpenApi"))
                Emitters.Documentation.ExportEmitter.Emit(this, document);
            if (Wants("StaticOpenApi")) Emitters.Documentation.StaticDocumentEmitter.Emit(this, document, prefix);
            if (endpoints.Count > 0) Json.Emit(this);
        }
    }

    private static int ReaderDiagnostic(string message)
    {
        bool Contains(string word) => message.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
        if (Contains("path signature") && Contains("unique")) return 103;
        if (Contains("operationId") && Contains("unique")) return 101;
        if (Contains("reference") && (Contains("resolve") || Contains("not found"))) return 3;
        if (Contains("version") && (Contains("OpenAPI") || Contains("unsupported"))) return 2;
        return 1;
    }

    internal void Add(string folder, string name, string source, string imports = "", bool requiresJwt = false, string? targetNamespace = null,
        bool sharedMessage = false, Emitters.Mediator.DispatchHook? dispatch = null)
    {
        ct.ThrowIfCancellationRequested();
        var ns = targetNamespace ?? (folder.Length == 0 ? Namespace : Namespace + "." + folder);
        var unit = $$"""
            // <auto-generated />
            #nullable enable
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Text.Json;
            using System.Text.Json.Serialization;
            {{imports}}
            namespace {{ns}};
            {{source}}
            """;
        var hint = folder == "Models" && targetNamespace != null
            ? $"SharedModel.{ns}.{name}.g.cs"
            : sharedMessage ? $"SharedMessage.{ns}.{name}.g.cs" : $"{Name}.{ns}.{name}.g.cs";
        if (!hints.Add(hint))
        {
            // Message claims independently reject incompatible kinds and response types.
            if (sharedMessage) return;
            throw new ContractError(201, $"Conflicting generated file '{hint}'.");
        }
        files.Add(new(hint, unit, requiresJwt, format, Deferred: DeferEndpoints && folder == "Endpoints" && !requiresJwt, Dispatch: dispatch));
    }

    internal void Claim(int id, string name, string? shape = null)
    {
        if (id == 102)
        {
            if (messageClaims.TryGetValue(name, out var previous))
            {
                if (shape == null || shape != previous)
                    throw new ContractError(102, $"Conflicting message '{name}' at '{anchor}'.");
                return;
            }
            messageClaims.Add(name, shape);
        }
        claims.Add(new(id, name, Locate(anchor), shape));
    }
    internal void ClaimSchema(string name, string id, string source)
    {
        var schema = SourceDocument["components"]?["schemas"]?[id]?.AsObject()
            ?? throw new ContractError(201, $"Missing shared schema '{id}'.");
        var declaration = string.Join("\n", source.Split('\n').Where(line =>
            !line.TrimStart().StartsWith("///", StringComparison.Ordinal)));
        claims.Add(new(201, name, Locate(id), declaration + SchemaShape.Of(schema, SourceDocument, ct)));
    }

    internal void Report(int id, string message, string? at = null) =>
        diagnostics.Add(Issue(id, message, Locate(at ?? anchor)));

    private Location Locate(string? key)
    {
        int offset = string.IsNullOrEmpty(key) ? -1 : input.Text.IndexOf(key!, StringComparison.Ordinal);
        var span = offset < 0 ? new TextSpan(0, 0) : new TextSpan(offset, key!.Length);
        return Location.Create(input.Path, span, text.Lines.GetLinePositionSpan(span));
    }

    internal Generation Complete() => new(diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error)
        ? [] : files.OrderBy(f => f.Hint, StringComparer.Ordinal).ToImmutableArray(),
        diagnostics.ToImmutableArray(), claims.ToImmutableArray(), externals.Values.ToImmutableArray());

    private string RoutePrefix(OpenApiDocument document, JsonObject options)
    {
        var prefix = input.Prefix.Length > 0 ? input.Prefix : options["routePrefix"]?.GetValue<string>();
        if (prefix == null)
        {
            foreach (var server in document.Servers ?? [])
            {
                var url = server.Url ?? "";
                if (url.IndexOfAny(['{','}', '?','#']) >= 0)
                    throw new ContractError(9, "Specify a concrete RoutePrefix.");
                var path = (Uri.TryCreate(url, UriKind.Absolute, out var uri) && !uri.IsFile ? uri.AbsolutePath : url).Trim('/');
                if (prefix != null && prefix != path) throw new ContractError(9, "Ambiguous server paths.");
                prefix = path;
            }
        }
        if (string.IsNullOrEmpty(prefix?.Trim('/'))) return "";
        if (prefix!.IndexOfAny(['{','}', '?','#',':','\\']) >= 0 || prefix.Contains("//"))
            throw new ContractError(9, "Expected a concrete route prefix.");
        return "/" + prefix.Trim('/');
    }

    internal bool UsesUserCache { get; set; }

    private void Register(OpenApiDocument document, string prefix, List<string> endpoints)
    {
        var authorization = HasSchemePolicy
            ? Emitters.Authorization.SchemePolicyEmitter.Registration(Name) : "";
        var calls = string.Join("\n", endpoints.Select(n => $"Endpoints.{n}Endpoint.Map(group);"));
        Add("", Name + "Registration", $$"""
            public static partial class {{Name}}EndpointRegistration
            {
                {{authorization}}
                {{(UsesUserCache ? "internal static partial void ConfigureUserCache(global::Microsoft.AspNetCore.Builder.RouteHandlerBuilder endpoint, int seconds);" : "")}}
                {{Emitters.Documentation.ContractMetadataEmitter.Types}}

                static partial void OnValidationError(global::Microsoft.AspNetCore.Http.HttpContext http,
                    Dictionary<string, string[]> errors, ref global::Microsoft.AspNetCore.Http.IResult? result);

                internal static global::Microsoft.AspNetCore.Http.IResult ValidationError(
                    global::Microsoft.AspNetCore.Http.HttpContext http, Dictionary<string, string[]> errors)
                {
                    global::Microsoft.AspNetCore.Http.IResult? result = null;
                    OnValidationError(http, errors, ref result);
                    return result ?? global::Microsoft.AspNetCore.Http.Results.ValidationProblem(errors);
                }

                public static RouteGroupBuilder Map{{Name}}Endpoints(this IEndpointRouteBuilder endpoints)
                {
                    var group = endpoints.MapGroup({{Quote(prefix)}}).WithMetadata({{Emitters.Documentation.ContractMetadataEmitter.Document(document)}});
                    {{calls}}
                    return group;
                }
            }
            """, "using Microsoft.AspNetCore.Builder; using Microsoft.AspNetCore.Routing; using Microsoft.Extensions.DependencyInjection;");
    }
}
