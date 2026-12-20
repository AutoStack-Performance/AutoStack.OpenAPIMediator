using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.OpenApi.YamlReader;
using SharpYaml.Serialization;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;

namespace AutoStack.OpenAPIMediator.Core;

public static class ContractParser
{
    /// <summary>Reads the supplied text only. A result with errors has no usable document.</summary>
    public static ReadResult Parse(string text, string file, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var settings = new OpenApiReaderSettings { LoadExternalRefs = false };
        settings.AddYamlReader();
        var format = Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".yaml" or ".yml" => "yaml",
            ".json" => "json",
            _ => throw new ArgumentException("Expected a .yaml, .yml or .json file.", nameof(file))
        };

        ReadResult result;
        try
        {
            try { result = OpenApiDocument.Parse(text, format, settings); }
            catch (NullReferenceException)
            {
                result = BooleanSchemaReader.Retry(text, format, settings, cancellationToken)
                    ?? throw new FormatException("The OpenAPI reader rejected the document.");
            }
            if (result.Diagnostic is { SpecificationVersion: OpenApiSpecVersion.OpenApi3_0, Errors.Count: 0 } &&
                result.Document?.Components?.Schemas is { } schemas && text.IndexOf("nullable", StringComparison.Ordinal) >= 0)
                RestoreNullableReferences(schemas, text, format, cancellationToken);
            if (result.Diagnostic is { SpecificationVersion: OpenApiSpecVersion.OpenApi3_2 } diagnostic32)
                OpenApi32ReaderChecks.Check(text, format, diagnostic32, cancellationToken);
        }
        catch (Exception ex) when (ex is OpenApiUnsupportedSpecVersionException or OpenApiException or JsonException or SharpYaml.YamlException
            or InvalidOperationException or FormatException or ArgumentException)
        {
            result = new ReadResult
            {
                Diagnostic = new OpenApiDiagnostic { Errors = { new OpenApiError("", ex.Message) } }
            };
        }

        cancellationToken.ThrowIfCancellationRequested();
        var diagnostic = result.Diagnostic ??= new OpenApiDiagnostic();
        if (diagnostic.Errors.Count == 0 && diagnostic.SpecificationVersion is not
            (OpenApiSpecVersion.OpenApi3_0 or OpenApiSpecVersion.OpenApi3_1 or OpenApiSpecVersion.OpenApi3_2))
        {
            diagnostic.Errors.Add(new OpenApiError("#/openapi", "Expected OpenAPI 3.0.x, 3.1.x or 3.2.x."));
        }
        if (diagnostic.Errors.Count > 0)
        {
            result.Document = null;
        }
        else if (result.Document != null && text.IndexOf("additionalProperties", StringComparison.Ordinal) >= 0)
        {
            new OpenApiWalker(new ClosedObjects(cancellationToken)).Walk(result.Document);
        }
        return result;
    }

    internal static JsonNode? ReadSource(string text, string format)
    {
        if (format != "yaml") return JsonNode.Parse(text);
        using var input = new StringReader(text);
        var yaml = new YamlStream();
        yaml.Load(input);
        return yaml.Documents.Count == 1 ? YamlConverter.ToJsonNode(yaml.Documents[0]) : null;
    }

    // The 3.0 reader drops nullable on an untyped allOf wrapper. TypeSpec uses
    // these to annotate component properties. Never change the shared reference.
    private static void RestoreNullableReferences(IEnumerable<KeyValuePair<string, IOpenApiSchema>> schemas,
        string text, string format, CancellationToken ct)
    {
        JsonNode? source = null;
        foreach (var component in schemas)
        {
            ct.ThrowIfCancellationRequested();
            if (component.Value is not OpenApiSchema { Properties: { } properties }) continue;
            foreach (var property in properties)
            {
                if (property.Value is not OpenApiSchema { Type: null, AllOf: { Count: 1 } parts } wrapper ||
                    parts[0] is not OpenApiSchemaReference { Type: { } type }) continue;
                source ??= ReadSource(text, format);
                if (source?["components"]?["schemas"]?[component.Key]?["properties"]?[property.Key] is JsonObject raw &&
                    !raw.ContainsKey("type") && raw["nullable"] is JsonValue flag &&
                    flag.TryGetValue<bool>(out var nullable) && nullable)
                    wrapper.Type = type | JsonSchemaType.Null;
            }
        }
    }

    // TypeSpec emits the always-false schema {not: {}} for sealed objects.
    // Resolve this at the reader boundary so every binding and serializer sees the same rule.
    private sealed class ClosedObjects(CancellationToken ct) : OpenApiVisitorBase
    {
        public override void Visit(IOpenApiSchema schema)
        {
            ct.ThrowIfCancellationRequested();
            if (schema is not OpenApiSchema { AdditionalProperties: OpenApiSchema { Not: OpenApiSchema inner } } obj)
                return;
            using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            inner.SerializeAsV31(new OpenApiJsonWriter(output));
            if (System.Text.Json.Nodes.JsonNode.Parse(output.ToString()) is not System.Text.Json.Nodes.JsonObject { Count: 0 })
                return;
            obj.AdditionalProperties = null;
            obj.AdditionalPropertiesAllowed = false;
        }
    }
}
