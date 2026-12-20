using AutoStack.OpenAPIMediator.Generator.Emitters.Xml;
using AutoStack.OpenAPIMediator.Generator.Emitters.Streaming;
using System.Net;
using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Emitters.Headers;
using AutoStack.OpenAPIMediator.Generator.Emitters.RequestBody;
using AutoStack.OpenAPIMediator.Generator.Emitters.Serialization;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Responses;

internal sealed class ResponseEmitter(ModelPipeline models, string name, OperationContext source, bool head,
    string prefix, string route, string folder, string messageNamespace)
{
    private readonly OpenApiOperation operation = source.Operation;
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
    private string? retryAfter;
    private OutcomeEmitter? outcomes;
    internal bool HasOutcomes => outcomes != null;
    internal string Declare(List<Binding> parameters, bool directApplicationBody)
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
        var single = successes.Count == 1 && !successes[0].Range ? successes[0] : null;
        var infer = conventions.InferApplicationResults && conventions.ApplicationResult(id) == null &&
            !conventions.Customize(id, "Response") && !conventions.Customize(id, "MessageResponse") && !head;
        var locationTemplate = conventions.Operation(id, 3);
        var delaySeconds = conventions.Operation(id, 6);
        var selected = conventions.Operation(id, 7);
        if (infer && single != null)
        {
            var jsonBody = single.Media == "application/json" && single.Type != null;
            if (jsonBody || single.Status == 204)
                selected ??= ResponseInference.Outcomes(operation, jsonBody && single.Type!.EndsWith("?", StringComparison.Ordinal), single.Status == 204);
            var hasLocation = single.Headers.Any(h => h.Wire.Equals("Location", StringComparison.OrdinalIgnoreCase));
            if (operation.Extensions?.ContainsKey("x-location-template") == true && !hasLocation)
                throw new ContractError(106, $"x-location-template requires Location on {id}.");
            if (hasLocation && locationTemplate == null && single.Type != null &&
                single.Media is { } contentType && RequestBodyEmitter.IsJson(contentType))
            {
                var schema = operation.Responses[single.Status.ToString(System.Globalization.CultureInfo.InvariantCulture)].Content![single.Media!].Schema;
                locationTemplate = ResponseInference.Location(source, prefix, route, schema, single.Status, parameters);
            }
            if (locationTemplate != null && single.Status == 202)
                delaySeconds ??= single.Headers.Find(h => h.Wire.Equals("Retry-After", StringComparison.OrdinalIgnoreCase))?.Schema.Default?.ToJsonString();
        }
        var missingResource = infer && folder == "Commands" && selected == "404" &&
            conventions.Operation(id, 7) == null && conventions.Operation(id, 2) == null &&
            single is { Media: "application/json", Type: { } payload } && !payload.EndsWith("?", StringComparison.Ordinal);
        if (missingResource) selected = null;
        if (delaySeconds is { } seconds)
        {
            var retry = successes.Count == 1 && successes[0].Status == 202
                ? successes[0].Headers.Find(h => h.Wire.Equals("Retry-After", StringComparison.OrdinalIgnoreCase))
                : null;
            if (retry == null || retry.Json || Kind(retry.Schema) != JsonSchemaType.Integer ||
                locationTemplate == null ||
                !int.TryParse(seconds, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var delay) ||
                Outside(retry.Schema.Minimum, v => delay < v) || Outside(retry.Schema.Maximum, v => delay > v) ||
                Outside(retry.Schema.ExclusiveMinimum, v => delay <= v) || Outside(retry.Schema.ExclusiveMaximum, v => delay >= v) ||
                retry.Schema.Enum?.Count > 0 || retry.Schema.MultipleOf != null)
                throw new ContractError(106, $"RetryAfterSeconds requires a valid nonnegative delay, an integer Retry-After header and a configured 202 Location on {id}.");
            retryAfter = delay.ToString(System.Globalization.CultureInfo.InvariantCulture);
            successes[0].Headers.Remove(retry);

            static bool Outside(string? raw, Func<decimal, bool> invalid) => raw != null &&
                (!decimal.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) || invalid(value));
        }
        if (locationTemplate is { } template)
        {
            if (conventions.Customize(id, "Response") || conventions.Customize(id, "MessageResponse"))
                throw new ContractError(106, $"Select either Location or a custom response on {id}.");
            if (successes.Count != 1 || successes[0] is not { Status: 200 or 201 or 202, Media: { } mediaType, Type: { } bodyType } ||
                !RequestBodyEmitter.IsJson(mediaType) || bodyType.EndsWith("?", StringComparison.Ordinal) ||
                successes[0].Headers.Count != 1 || !successes[0].Headers[0].Wire.Equals("Location", StringComparison.OrdinalIgnoreCase))
                throw new ContractError(106, $"Location requires a JSON 200, 201 or 202 with a Location header on {id}.");
            var schema = operation.Responses![successes[0].Status.ToString(System.Globalization.CultureInfo.InvariantCulture)].Content![mediaType].Schema!;
            location = CreatedLocation.Build(id, template, parameters, schema, successes[0].Status == 201,
                selected == null ? "result" : "success");
            successes[0].Headers.Clear();
        }
        if (bool.TryParse(conventions.Operation(id, 2), out var enabled) && enabled &&
            operation.Responses!.ContainsKey("404"))
        {
            if (successes.Count != 1 || successes[0] is not { Wrapped: false, Type: { } directType, Media: { } json } ||
                !RequestBodyEmitter.IsJson(json) || directType.EndsWith("?", StringComparison.Ordinal))
                throw new ContractError(106, $"NullableResponse requires one non-null JSON success on {id}.");
            nullable = true;
        }
        if (infer && selected == null && conventions.Operation(id, 2) == null &&
            (folder == "Queries" || missingResource) && CanUseApplicationBody && operation.Responses.ContainsKey("404"))
            nullable = true;
        var resultNamespace = conventions.Operation(id, 8);
        if (selected != null && resultNamespace == null && single != null)
        {
            if (single.Status == 204)
                resultNamespace = messageNamespace;
            else if (single.Type is { } resultType && resultType.StartsWith("global::", StringComparison.Ordinal) &&
                !resultType.StartsWith("global::" + models.Run.Namespace + ".", StringComparison.Ordinal) &&
                !resultType.StartsWith("global::System.", StringComparison.Ordinal) && !resultType.Contains("<") && resultType.LastIndexOf('.') > 8)
                resultNamespace = resultType.Substring(8, resultType.LastIndexOf('.') - 8);
        }
        if (selected != null && single is { Status: 204, Wrapped: false } && infer)
        {
            outcomes = new OutcomeEmitter(models, name, resultNamespace!);
            return outcomes.Declare(operation, selected, 204, "");
        }
        if (selected is { } statuses)
        {
            if (nullable || conventions.ApplicationResult(id) != null || conventions.Customize(id, "Response") ||
                conventions.Customize(id, "MessageResponse") || successes.Count != 1 ||
                successes[0] is not { Status: 200 or 201 or 202, Type: { } body, Media: "application/json", Wrapped: false, Sequence: null } ||
                (successes[0].Status != 200 && location == null) || head)
                throw new ContractError(106, $"ErrorOutcomes on {id} requires one direct JSON success with no conflicting response conventions.");
            outcomes = new OutcomeEmitter(models, name, resultNamespace ?? models.Run.Namespace + ".Results");
            return outcomes.Declare(operation, statuses, successes[0].Status, body);
        }
        if (resultNamespace != null)
            throw new ContractError(106, $"ResultNamespace requires ErrorOutcomes on {id}.");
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
        if (multi) declarations.Add($"public union {ResultName}({string.Join(", ", successes.Select(c => c.Name))});");
        foreach (var response in successes)
        {
            var properties = response.Headers.Select(h => h.Type + " " + h.Member).ToList();
            if (response.Type != null) properties.Insert(0, response.Type + " Body");
            if (response.Range) properties.Insert(0, "int StatusCode");
            var declaration = multi ? response.Name : ResultName;
            declarations.Add($"public sealed partial record {declaration}({string.Join(", ", properties)});");
        }
        if (models.Run.Wants("Models")) models.Run.Add("Results", ResultName, string.Join("\n", declarations));
        return Full(ResultName);
    }

    private string? byteMedia;
    private bool booleanNoContent;
    private string? applicationBody;

    // Resolve only after removing middleware headers and applying configured
    // success conventions. Preserve unions, JSON null, streams and custom media.
    internal bool CanUseApplicationBody => successes.Count == 1 && successes[0] is
        { Status: 200 or 201 or 202, Range: false, Wrapped: false, Media: "application/json", Type: { } wire, Sequence: null } &&
        (successes[0].Status == 200 || location != null) && !wire.EndsWith("?", StringComparison.Ordinal);

    internal void UseApplicationBody(string type)
    {
        if (type == "global::System.Byte[]" && successes.Count == 1 &&
            successes[0] is { Status: 200, Type: BinaryEmitter.Type, Wrapped: false, Media: { } media })
        {
            byteMedia = media;
            return;
        }
        if (type == "global::System.Boolean" && successes.Count == 1 &&
            successes[0] is { Status: 204, Type: null, Wrapped: false } && operation.Responses!.ContainsKey("404"))
        {
            booleanNoContent = true;
            return;
        }
        if (type == "global::Mediator.Unit" && successes.Count == 1 &&
            successes[0] is { Status: 204, Type: null, Wrapped: false }) return;
        if (!CanUseApplicationBody || nullable != type.EndsWith("?", StringComparison.Ordinal) ||
            type == "global::Mediator.Unit")
            throw new ContractError(106, $"An application result requires a Response hook on {operation.OperationId} unless it supplies the JSON 200 or configured Created or Accepted body with matching nullability.");
        applicationBody = models.Run.Json.Track(type.TrimEnd('?'));
        // The framework exporter must describe the actual application body.
        if (successIndex < 0) throw new ContractError(106, $"Missing success metadata for {operation.OperationId}.");
        metadata[successIndex] = $".Produces<{applicationBody}>({successes[0].Status}, \"application/json\")";
    }

    internal string Metadata() => string.Concat(metadata);

    internal string Translate(bool upload)
    {
        if (outcomes != null) return outcomes.Translate(location, retryAfter);
        if (stream != null) return stream.Write(checkUpload: upload);
        if (byteMedia != null) return $"return global::Microsoft.AspNetCore.Http.Results.Bytes(result, {Quote(byteMedia)});";
        if (booleanNoContent)
            return "if (!result) return global::Microsoft.AspNetCore.Http.Results.NotFound();\nreturn global::Microsoft.AspNetCore.Http.Results.NoContent();";
        bool multiple = successes.Count > 1;
        var lines = new List<string>();
        if (nullable) lines.Add("if (result is not { } found) return global::Microsoft.AspNetCore.Http.Results.NotFound();");
        if (retryAfter != null) lines.Add($"http.Response.Headers.RetryAfter = {Quote(retryAfter)};");
        if (applicationBody != null)
        {
            var factory = successes[0].Status == 202 ? "Accepted" : "Created";
            if (successes[0].Status == 200 && location != null) lines.Add($"http.Response.Headers.Location = {location};");
            lines.Add(successes[0].Status == 200
                ? $"return global::Microsoft.AspNetCore.Http.TypedResults.Ok<{applicationBody}>({(nullable ? "found" : "result")});"
                : $"return global::Microsoft.AspNetCore.Http.TypedResults.{factory}<{applicationBody}>({location}, {(nullable ? "found" : "result")});");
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
