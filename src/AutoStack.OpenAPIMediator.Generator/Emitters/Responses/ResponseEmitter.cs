using AutoStack.OpenAPIMediator.Generator.Emitters.Xml;
using AutoStack.OpenAPIMediator.Generator.Emitters.Streaming;
using System.Net;
using AutoStack.OpenAPIMediator.Generator.Emitters.Headers;
using AutoStack.OpenAPIMediator.Generator.Emitters.RequestBody;
using AutoStack.OpenAPIMediator.Generator.Emitters.Serialization;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Responses;

internal sealed class ResponseEmitter(ModelPipeline models, string name, OpenApiOperation operation, bool head)
{
    private sealed record Case(int Status, string? Type, string? Media, List<Header> Headers, string Name, IOpenApiSchema? Xml, StreamEmitter? Sequence = null, bool Range = false)
    {
        internal bool Wrapped => Range || Headers.Count > 0;
    }
    private StreamEmitter? stream;
    internal bool Streaming => stream != null;
    internal string Negotiate() => stream?.Negotiate() ?? "";
    private readonly List<Case> successes = [];
    private readonly List<string> metadata = [];
    private int successIndex = -1;
    private string ResultName => name + "Result";
    private string Full(string type) => $"global::{models.Run.Namespace}.Results.{type}";

    private bool nullable;
    private string? location;
    internal string Declare(bool query, bool directApplicationBody)
    {
        if (operation.Responses == null) throw new ContractError(109, "Missing responses.");
        foreach (var pair in operation.Responses.OrderBy(r => r.Key, StringComparer.Ordinal))
        {
            bool fallback = pair.Key == "default";
            bool range = pair.Key.Length == 3 && pair.Key[0] is >= '1' and <= '5' && pair.Key.Substring(1) == "XX";
            if (!int.TryParse(range ? pair.Key[0] + "00" : pair.Key, out var status) && !fallback ||
                !fallback && (status < 100 || status > 599))
                throw new ContractError(106, $"Invalid HTTP response status {pair.Key}.");
            var response = pair.Value;
            var caseName = name + (range ? "Status" + pair.Key : Enum.GetName(typeof(HttpStatusCode), status) ?? "Status" + status);
            bool success = status is >= 200 and < 300;
            void Add(string variant, string? type = null, string? media = null, IOpenApiSchema? xml = null, StreamEmitter? sequence = null)
            {
                if (fallback)
                {
                    var argument = type == null ? "" : "typeof(" + type.TrimEnd('?') + ")";
                    metadata.Add($".WithMetadata(new global::Microsoft.AspNetCore.Mvc.ProducesDefaultResponseTypeAttribute({argument}))");
                    return;
                }
                // ASP.NET's Produces metadata accepts individual codes. Preserve ranges in
                // the document and never invent a concrete code for a wildcard response.
                if (!range)
                {
                    var formats = sequence == null ? Quote(media ?? "") : string.Join(", ", sequence.Media.Select(Quote));
                    var body = sequence?.Type ?? type;
                    if (success) successIndex = metadata.Count;
                    metadata.Add(body == null ? $".Produces({status})" : $".Produces<{body.TrimEnd('?')}>({status}, {formats})");
                }
                if (!success) return;
                var headers = HeaderEmitter.Read(models, response, variant, operation.OperationId);
                if (range && headers.Any(h => h.Member == "StatusCode"))
                    throw new ContractError(106, "Header conflicts with the status code member.");
                successes.Add(new(status, type, media, headers, variant, xml, sequence, range));
            }
            if (response.Content is not { Count: > 0 } content)
            {
                Add(caseName);
                continue;
            }
            if (head || status is 204 or 205 or 304 || !fallback && status < 200)
                throw new ContractError(106, $"Unsupported response content on {pair.Key}.");
            var ordinary = content.Where(p => !models.Run.Is32 || !StreamEmitter.IsSequence(p.Key)).ToArray();
            if (ordinary.Length < content.Count)
            {
                var streams = StreamEmitter.Bind(models, response, status, caseName);
                foreach (var sequence in streams)
                {
                    var variant = streams.Length > 1 ? caseName + Pascal(sequence.Media[0]) :
                        ordinary.Length > 0 ? caseName + "Stream" : caseName;
                    Add(variant, $"global::System.Collections.Generic.IAsyncEnumerable<{sequence.Type}>", sequence: sequence);
                }
            }
            foreach (var item in ordinary)
            {
                var media = item.Key;
                var schema = item.Value.Schema;
                var variant = caseName + (ordinary.Length == 1 ? "" : media == "*/*" ? "Any" : Pascal(media));
                if (media.EndsWith("/*", StringComparison.Ordinal))
                {
                    // Pick a concrete representation inside the declared range.
                    media = media switch
                    {
                        "text/*" => "text/plain",
                        "application/*" or "*/*" when schema == null || schema.Format == "binary" => "application/octet-stream",
                        "application/*" or "*/*" => "application/json",
                        _ => throw new ContractError(106, $"Supply a concrete format for '{media}'.")
                    };
                }
                if (BinaryEmitter.Matches(media, schema)) Add(variant, BinaryEmitter.Type, media);
                else if (media == "text/plain" && (schema == null || Kind(schema) == JsonSchemaType.String))
                    Add(variant, "string", media);
                else
                {
                    var xml = XmlEmitter.Accepts(media) && schema != null && Kind(schema) == JsonSchemaType.Object ? schema : null;
                    if (xml == null && !RequestBodyEmitter.IsJson(media) || schema == null)
                        throw new ContractError(106, $"Unsupported response '{media}'.");
                    var body = success && directApplicationBody
                        ? models.Run.Json.WithTracking(false, () => models.TypeOf(schema, variant + "Body", false))
                        : models.TypeOf(schema, variant + "Body", false);
                    Add(variant, body, media, xml);
                }
            }
        }
        var conventions = models.Run.Conventions;
        var id = operation.OperationId!;
        if (query && bool.TryParse(conventions.Operation(id, 2), out var enabled) && enabled &&
            operation.Responses!.ContainsKey("404"))
        {
            if (successes.Count != 1 || successes[0] is not { Wrapped: false, Type: { } directType, Media: { } json } ||
                !RequestBodyEmitter.IsJson(json) || directType.EndsWith("?", StringComparison.Ordinal))
                throw new ContractError(106, $"NullableResponse requires one non-null JSON success on {id}.");
            nullable = true;
        }
        if (conventions.Operation(id, 3) is { } template)
        {
            if (conventions.Customize(id, "Response"))
                throw new ContractError(106, $"Select either Location or a custom response on {id}.");
            if (successes.Count != 1 || successes[0] is not { Status: 201, Media: { } mediaType, Type: { } bodyType } ||
                !RequestBodyEmitter.IsJson(mediaType) || bodyType.EndsWith("?", StringComparison.Ordinal) ||
                successes[0].Headers.Count != 1 || !successes[0].Headers[0].Wire.Equals("Location", StringComparison.OrdinalIgnoreCase))
                throw new ContractError(106, $"Location requires a JSON 201 with a Location header on {id}.");
            var match = System.Text.RegularExpressions.Regex.Match(template, @"\A(/[a-zA-Z0-9._~/-]*/?)\{([a-zA-Z0-9_]+)\}\z");
            var prefix = match.Groups[1].Value;
            var wire = match.Groups[2].Value;
            var schema = operation.Responses!["201"].Content![mediaType].Schema!;
            if (!match.Success || prefix.Contains("//") || !prefix.EndsWith("/", StringComparison.Ordinal) ||
                prefix.Split('/').Any(part => part is "." or "..") || schema.Required?.Contains(wire) != true ||
                schema.Properties?.TryGetValue(wire, out var member) != true || AllowsNull(member) ||
                Kind(member) is not (JsonSchemaType.Integer or JsonSchemaType.String) || member.Enum?.Count > 0)
                throw new ContractError(106, $"Location needs a local path ending in a required identifier on {id}.");
            successes[0].Headers.Clear();
            location = $"{Quote(prefix)} + Uri.EscapeDataString(Convert.ToString(result.{Pascal(wire)}, CultureInfo.InvariantCulture)!)";
        }
        // A pure sequence can use Mediator's stream dispatch. Other handlers select a
        // typed result first so status and headers are known before enumeration.
        if (successes.Count == 1 && !successes[0].Wrapped && successes[0].Sequence is { } direct)
        {
            stream = direct;
            return direct.Type;
        }
        if (successes.Count == 0) throw new ContractError(109, "Declare a success response.");
        if (successes.Count == 1 && !successes[0].Wrapped)
            return nullable ? successes[0].Type + "?" : successes[0].Type ?? "global::Mediator.Unit";

        var declarations = new List<string>();
        bool multi = successes.Count > 1;
        if (multi) declarations.Add($"public closed partial record {ResultName};");
        foreach (var response in successes)
        {
            var properties = response.Headers.Select(h => h.Type + " " + h.Member).ToList();
            if (response.Type != null) properties.Insert(0, response.Type + " Body");
            if (response.Range) properties.Insert(0, "int StatusCode");
            var declaration = multi ? response.Name : ResultName;
            var parent = multi ? " : " + ResultName : "";
            declarations.Add($"public sealed partial record {declaration}({string.Join(", ", properties)}){parent};");
        }
        if (models.Run.Wants("Models")) models.Run.Add("Results", ResultName, string.Join("\n", declarations));
        return Full(ResultName);
    }

    private string? applicationBody;

    internal void UseApplicationBody(string type)
    {
        if (successes.Count != 1 || successes[0] is not
            { Status: 200 or 201, Range: false, Wrapped: false, Media: "application/json", Type: { } wire, Sequence: null } ||
            (successes[0].Status == 201 && location == null) ||
            wire.EndsWith("?", StringComparison.Ordinal) || nullable != type.EndsWith("?", StringComparison.Ordinal) ||
            type == "global::Mediator.Unit")
            throw new ContractError(106, $"An application result requires a Response hook on {operation.OperationId} unless it supplies the JSON 200 or configured Created body with matching nullability.");
        applicationBody = models.Run.Json.Track(type.TrimEnd('?'));
        // The framework exporter must describe the actual application body.
        if (successIndex < 0) throw new ContractError(106, $"Missing success metadata for {operation.OperationId}.");
        metadata[successIndex] = $".Produces<{applicationBody}>({successes[0].Status}, \"application/json\")";
    }

    internal string Metadata() => string.Concat(metadata);

    internal string Translate(bool upload)
    {
        if (stream != null) return stream.Write(checkUpload: upload);
        bool multiple = successes.Count > 1;
        var lines = new List<string>();
        if (nullable) lines.Add("if (result is not { } found) return global::Microsoft.AspNetCore.Http.Results.NotFound();");
        if (applicationBody != null)
        {
            lines.Add(location == null
                ? $"return global::Microsoft.AspNetCore.Http.TypedResults.Ok<{applicationBody}>({(nullable ? "found" : "result")});"
                : $"return global::Microsoft.AspNetCore.Http.TypedResults.Created<{applicationBody}>({location}, result);");
            return string.Join("\n", lines);
        }
        if (location != null) lines.Add($"http.Response.Headers.Location = {location};");
        if (multiple) lines.Add("switch (result) {");
        foreach (var response in successes)
        {
            var variable = multiple ? "response" + response.Status : "result";
            if (multiple) lines.Add($"case {Full(response.Name)} {variable}: {{");
            string status = response.Range ? variable + ".StatusCode" : response.Status.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (response.Range)
            {
                var explicitCodes = successes.Where(s => !s.Range).Select(s => s.Status).Distinct().ToList();
                if (response.Type != null) explicitCodes.AddRange([204, 205]);
                var disallowed = string.Concat(explicitCodes.Distinct().Select(n => " or " + n));
                lines.Add($"if ({status} is < 200 or > 299{disallowed}) throw new InvalidOperationException(\"Invalid or explicitly mapped success status.\");");
            }
            if (response.Sequence != null) lines.Add(response.Sequence.Negotiate());
            else if (response.Media != null && successes.Any(c => c != response && c.Status == response.Status && c.Range == response.Range))
                lines.Add(new StreamEmitter("", response.Status, [response.Media]).Negotiate(response.Type == BinaryEmitter.Type ? $"await {variable}.Body.DisposeAsync();" : ""));
            lines.AddRange(HeaderEmitter.Write(response.Headers, variable));
            string body = multiple || response.Wrapped ? variable + ".Body" : nullable ? "found" : variable;
            if (response.Sequence != null) lines.Add(response.Sequence.Write(body, status));
            else if (response.Type == null) lines.Add($"return global::Microsoft.AspNetCore.Http.Results.StatusCode({status});");
            else if (response.Type == BinaryEmitter.Type) lines.Add(BinaryEmitter.Write(body, response.Media!, status));
            else if (response.Media == "text/plain") lines.Add($"return global::Microsoft.AspNetCore.Http.Results.Text({body}, \"text/plain\", statusCode: {status});");
            else if (response.Xml != null) lines.Add(new XmlEmitter(false).Write(response.Xml, body, response.Media!, status));
            else lines.AddRange(JsonResponseEmitter.Write(response.Type, body, response.Media!, status));
            if (multiple) lines.Add("}");
        }
        if (multiple) lines.Add("default: throw new InvalidOperationException(\"Unknown response case.\"); }");
        return string.Join("\n", lines);
    }
}
