using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.RequestBody;

// Bind exactly one representation before constructing the command. Each branch
// reuses the single-media decoder and passes its own model to validation.
internal static class MediaChoiceEmitter
{
    internal static Binding Bind(OperationContext source, ModelPipeline models, string name, IOpenApiRequestBody body)
    {
        var model = name + "Input";
        var declarations = new List<string>();
        var branches = new List<string>();
        var cases = new Dictionary<string, Binding>();
        models.Run.Claim(201, models.Full(model));
        foreach (var pair in body.Content!)
        {
            string media = pair.Key;
            var variant = name + (media == "*/*" ? "AnyMedia" : Pascal(media));
            var single = new OpenApiRequestBody { Required = true, Content = new Dictionary<string, IOpenApiMediaType> { [media] = pair.Value } };
            var inputs = new List<Binding>();
            RequestBodyEmitter.Bind(source, models, variant, [], inputs, single);
            var input = inputs.Single();
            var record = input.StreamUpload && pair.Value.ItemSchema is OpenApiSchemaReference reference
                ? name + Pascal(reference.Reference.Id!) + "Input" : variant + "Input";
            if (!cases.TryGetValue(models.Full(record), out var previous))
            {
                models.Run.Claim(201, models.Full(record));
                cases.Add(models.Full(record), input);
                declarations.Add($"public sealed partial record {record}({input.Type} Body);");
            }
            else if (!input.StreamUpload || previous.Type != input.Type)
                throw new ContractError(201, $"Duplicate input case {record}.");
            var decode = input.Reader;
            if (decode == null)
            {
                var type = input.SchemaValidator == null ? input.Type : "JsonElement";
                decode = $$"""
                    var payload = await JsonSerializer.DeserializeAsync(http.Request.Body, WireJson.Info<{{type}}>(), ct);
                    """;
                if (input.SchemaValidator != null)
                    decode += $"if (!{input.SchemaValidator}.Accepts(payload)) throw new JsonException(); var boundInput = {input.SchemaValidator}.Project(payload);";
                else decode += input.Type.EndsWith("?", StringComparison.Ordinal)
                    ? "var boundInput = payload;" : "if ((object?)payload == null) throw new JsonException(); var boundInput = payload!;";
            }
            branches.Add($$"""
                if (string.Equals(contentKind, {{Quote(media)}}, StringComparison.OrdinalIgnoreCase))
                {
                    {{decode}}
                    selectedInput = new {{models.Full(record)}}(boundInput);
                }
                """);
        }
        declarations.Insert(0, $"public union {model}({string.Join(", ", cases.Keys)});");
        if (models.Run.Wants("Models")) models.Run.Add("Models", model, string.Join("\n", declarations));
        var streaming = cases.Values.Any(input => input.StreamUpload);
        var typeName = body.Required ? models.Full(model) : Optional(models.Full(model));
        var reader = $$"""
            {{(streaming ? "bool finishedUpload = false;" : "")}}
            {{typeName}} selectedInput;
            try
            {
                var contentKind = http.Request.ContentType?.Split(';')[0].Trim();
                if (contentKind == null && !(http.Features.Get<global::Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>()?.CanHaveBody ?? http.Request.ContentLength > 0))
                {
                    {{(body.Required ? "return global::Microsoft.AspNetCore.Http.Results.BadRequest();" : "selectedInput = null;")}}
                }
                else {{string.Join("\nelse ", branches)}}
                else return global::Microsoft.AspNetCore.Http.Results.StatusCode(415);
            }
            catch (Exception invalidBody) when (invalidBody is JsonException or FormatException or OverflowException)
            {
                return global::Microsoft.AspNetCore.Http.Results.BadRequest();
            }
            """;
        return new("Input", "input", typeName, new OpenApiSchema(), body.Required, "", null, body.Content!.Keys.First(),
            Reader: reader, MediaChoices: body.Content!.Keys.ToArray(), Alternatives: cases, StreamUpload: streaming);
    }
}
