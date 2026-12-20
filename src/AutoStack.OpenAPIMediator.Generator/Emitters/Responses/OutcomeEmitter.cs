using System.Globalization;
using System.Net;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Responses;

// The application sees a closed set of outcomes. Only the selected payload reaches HTTP.
internal sealed class OutcomeEmitter(ModelPipeline models, string operationName, string resultNamespace)
{
    private sealed record Outcome(int Status, string Type, bool Problem);
    private readonly List<Outcome> cases = [];
    private string Result => operationName + "Result";
    private string Full(string type) => $"global::{resultNamespace}.{type}";
    private bool nullableBody;
    private string bodyType = "";

    internal string Declare(OpenApiOperation operation, string statuses, int success, string body)
    {
        var run = models.Run;
        var declarations = new List<string>();
        bodyType = body.TrimEnd('?');
        nullableBody = body.EndsWith("?", StringComparison.Ordinal);
        // An explicit success case distinguishes a successful null from an uninitialized union.
        if (nullableBody)
        {
            var wrapper = operationName + "Success";
            declarations.Add($"public sealed record {wrapper}({body} Body);");
            body = Full(wrapper);
        }
        if (success == 204)
        {
            declarations.Add($"public sealed record {operationName}NoContent;");
            body = Full(operationName + "NoContent");
        }
        cases.Add(new(success, body, false));
        foreach (var token in statuses.Split('+').OrderBy(s => s, StringComparer.Ordinal))
        {
            if (token.Length != 3 || !int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var code) ||
                code is < 400 or > 599 || cases.Any(c => c.Status == code) ||
                !operation.Responses!.TryGetValue(token, out var error) ||
                error.Headers?.Any(h => !run.Conventions.MiddlewareHeader(h.Key, operation.OperationId, true)) == true)
                throw new ContractError(106, $"Expected a unique declared error status without handler headers on {operation.OperationId}: '{token}'.");
            var problem = error.Content?.Count > 0;
            if (problem && (error.Content!.Count != 1 || !error.Content.TryGetValue("application/problem+json", out var content) ||
                content.Schema is { } schema && Kind(schema) != JsonSchemaType.Object))
                throw new ContractError(106, $"ErrorOutcomes requires Problem Details or an empty response on {operation.OperationId} {token}.");
            var type = operationName + (Enum.GetName(typeof(HttpStatusCode), code) ?? "Status" + token);
            declarations.Add(problem
                ? $"public sealed record {type}(string? Code = null, string? Title = null, string? Detail = null);"
                : $"public sealed record {type};");
            cases.Add(new(code, Full(type), problem));
        }

        declarations.Add($$"""
            [JsonConverter(typeof({{Result}}Converter))]
            public union {{Result}}({{string.Join(", ", cases.Select(c => c.Type))}});
            """);
        declarations.Add(Converter());
        var source = string.Join("\n", declarations);
        run.Claim(201, Full(Result), source);
        if (run.Wants("Models")) run.Add("Models", Result, source, targetNamespace: resultNamespace);
        foreach (var item in cases) run.Json.Track(item.Type);
        run.Json.ValueType(Full(Result));
        return run.Json.Track(Full(Result));
    }

    // Persist an explicit tag for replay. Different errors can have identical JSON shapes.
    private string Converter()
    {
        var reads = cases.Select(c => $"{c.Status} => ({Result})ReadBody<{c.Type}>(body, options),");
        var writes = cases.Select(c => $"case {c.Type} item: writer.WriteNumber(\"status\", {c.Status}); writer.WritePropertyName(\"body\"); JsonSerializer.Serialize(writer, item, Info<{c.Type}>(options)); break;");
        return $$"""
            public sealed class {{Result}}Converter : JsonConverter<{{Result}}>
            {
                private static global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> Info<T>(JsonSerializerOptions options) =>
                    (global::System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>)options.GetTypeInfo(typeof(T));

                private static T ReadBody<T>(JsonElement body, JsonSerializerOptions options) =>
                    body.Deserialize(Info<T>(options)) is { } value ? value : throw new JsonException();

                public override {{Result}} Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
                {
                    using var doc = JsonDocument.ParseValue(ref reader);
                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("status", out var status) ||
                        status.ValueKind != JsonValueKind.Number || !status.TryGetInt32(out var code) ||
                        !root.TryGetProperty("body", out var body)) throw new JsonException();
                    return code switch
                    {
                        {{string.Join("\n", reads)}}
                        _ => throw new JsonException("Unknown {{Result}} status.")
                    };
                }

                public override void Write(Utf8JsonWriter writer, {{Result}} value, JsonSerializerOptions options)
                {
                    writer.WriteStartObject();
                    switch (value)
                    {
                        {{string.Join("\n", writes)}}
                        default: throw new JsonException("Invalid {{Result}}.");
                    }
                    writer.WriteEndObject();
                }
            }
            """;
    }

    internal string Translate(string? location, string? retryAfter)
    {
        var lines = new List<string>();
        foreach (var error in cases.Skip(1))
        {
            var item = "error" + error.Status;
            lines.Add($"if (result is {error.Type} {item}) {{");
            if (error.Problem)
                lines.Add($$"""
                    if ({{item}}.Code != null || {{item}}.Title != null || {{item}}.Detail != null)
                        return global::Microsoft.AspNetCore.Http.Results.Problem(statusCode: {{error.Status}}, title: {{item}}.Title,
                            detail: {{item}}.Detail, extensions: {{item}}.Code == null ? null :
                                new Dictionary<string, object?> { ["code"] = {{item}}.Code });
                    """);
            lines.Add($"return global::Microsoft.AspNetCore.Http.Results.StatusCode({error.Status}); }}");
        }
        lines.Add($"if (result is not {cases[0].Type} success) throw new InvalidOperationException(\"Missing {Result} case.\");");
        if (cases[0].Status == 204)
        {
            lines.Add("return global::Microsoft.AspNetCore.Http.Results.NoContent();");
            return string.Join("\n", lines);
        }
        if (retryAfter != null) lines.Add($"http.Response.Headers.RetryAfter = {Quote(retryAfter)};");
        if (location != null && (cases[0].Status == 200 || !models.Run.Conventions.InferApplicationResults)) lines.Add($"http.Response.Headers.Location = {location};");
        var value = nullableBody ? "success.Body" : "success";
        if (nullableBody)
            lines.Add($"if (success.Body is null) return global::Microsoft.AspNetCore.Http.Results.Text(\"null\", \"application/json\", statusCode: {cases[0].Status});");
        if (models.Run.Conventions.InferApplicationResults && cases[0].Status == 200)
            lines.Add($"return global::Microsoft.AspNetCore.Http.TypedResults.Ok<{bodyType}>({value});");
        else if (models.Run.Conventions.InferApplicationResults)
        {
            var factory = cases[0].Status == 201 ? "Created" : "Accepted";
            lines.Add($"return global::Microsoft.AspNetCore.Http.TypedResults.{factory}<{bodyType}>({location}, {value});");
        }
        else
            lines.Add($"return global::Microsoft.AspNetCore.Http.Results.Json<{bodyType}>({value}, WireJson.Info<{bodyType}>(), statusCode: {cases[0].Status});");
        return string.Join("\n", lines);
    }
}
