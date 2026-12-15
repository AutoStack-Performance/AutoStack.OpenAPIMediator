using AutoStack.OpenAPIMediator.Generator.Emitters.Streaming;
using AutoStack.OpenAPIMediator.Generator.Emitters.Validation;
using AutoStack.OpenAPIMediator.Generator.Emitters.Multipart;
using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.RequestBody;

internal static class RequestBodyEmitter
{
    internal static void Bind(OperationContext source, ModelPipeline models, string name,
        HashSet<string> used, List<Binding> bindings, IOpenApiRequestBody? single = null)
    {
        if ((single ?? source.Operation.RequestBody) is { } body)
        {
            if (!used.Add("Input")) throw new ContractError(111, "Parameter conflicts with Input.");
            if (body.Content is not { Count: > 0 } || source.Method.Method is "GET" or "HEAD" or "TRACE")
                throw new ContractError(105, "Use a body on a method supporting request content.");
            var media = body.Content.Keys.First();
            var content = body.Content[media];
            var mode = Options(source.Operation, "name", "kind", "generate", "authorization", "route", "upload")["upload"]?.GetValue<string>();
            if (mode != null && (mode != "stream" || body.Content.Keys.Any(key => !StreamEmitter.IsSequence(key))))
                throw new ContractError(105, "Use upload: stream with a sequential media type.");
            if (body.Content.Count == 1 && media == "multipart/form-data" &&
                FileFormEmitter.TryBind(models, name, content, body.Required, bindings)) return;
            if (body.Content.All(p => BinaryEmitter.Matches(p.Key, p.Value.Schema)))
            {
                bindings.Add(new("Input", "input", body.Required ? BinaryEmitter.Type : Optional(BinaryEmitter.Type),
                    content.Schema ?? new OpenApiSchema(), body.Required, "", null, media,
                    Reader: BinaryEmitter.Read(body.Content, body.Required), MediaChoices: body.Content.Keys.ToArray()));
                return;
            }
            bool sequence = models.Run.Is32 && StreamEmitter.IsSequence(media);
            if (body.Content.Count > 1 && (!sequence || body.Content.Any(p =>
                    !StreamEmitter.IsSequence(p.Key) || p.Key == "text/event-stream" || p.Value.Schema != null ||
                    (p.Value.ItemSchema as OpenApiSchemaReference)?.Reference.Id is not { } id ||
                    id != (content.ItemSchema as OpenApiSchemaReference)?.Reference.Id)))
            {
                bindings.Add(MediaChoiceEmitter.Bind(source, models, name, body));
                return;
            }
            if (mode != null)
            {
                if (!sequence || !body.Required || content.ItemSchema == null ||
                    content.Schema != null || body.Content.Count > 1 && body.Content.ContainsKey("text/event-stream"))
                    throw new ContractError(105, "Streaming uploads require a required sequential body with itemSchema only.");
                var itemType = models.TypeOf(content.ItemSchema, name + "Item", true);
                var item = new Binding("Input", "record", itemType, content.ItemSchema, true, "", null);
                var validation = new ValidationEmitter(models).Emit([item], streamItem: true);
                var reader = SequenceReaderEmitter.Stream(media == "text/event-stream", itemType, body.Content.Keys, validation, single != null);
                bindings.Add(item with { Type = $"IAsyncEnumerable<{itemType}>", Reader = reader, Media = media,
                    StreamUpload = true, MediaChoices = body.Content.Keys.ToArray() });
                return;
            }
            var schema = content.Schema;
            IOpenApiSchema? extra = null;
            if (sequence || media.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
            {
                if (content.ItemSchema is { } item)
                {
                    var array = new OpenApiSchema { Type = JsonSchemaType.Array, Items = item };
                    if (schema == null) schema = array;
                    else if (Kind(schema) == JsonSchemaType.Array && schema.Items == null)
                    {
                        var original = (schema as OpenApiSchemaReference)?.RecursiveTarget ?? schema;
                        var copy = (OpenApiSchema)original.CreateShallowCopy();
                        copy.Items = item;
                        schema = copy;
                    }
                    else
                    {
                        if (Kind(schema) != JsonSchemaType.Array || schema.Items == null ||
                            models.TypeOf(schema.Items, name + "RequestItem", true) != models.TypeOf(item, name + "Item", true))
                            throw new ContractError(105, "itemSchema must match the array item type.");
                        extra = array;
                    }
                }
                if (sequence && (schema == null || Kind(schema) != JsonSchemaType.Array))
                    throw new ContractError(105, "Supply itemSchema or an array for a sequential upload.");
            }
            if (schema == null) throw new ContractError(105, $"Missing schema for '{media}'.");
            var tuple = models.Run.Is32 && media.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase)
                ? PositionalParts.Create(schema, source.Document) : null;
            if (tuple != null)
            {
                if (content.ItemSchema != null) throw new ContractError(105, "Use per-position schemas for heterogeneous multipart.");
                schema = tuple.Model;
            }
            string? validator = null;
            string type;
            if (IsJson(media) && JsonSchemaEmitter.Needed(schema))
            {
                (validator, type) = JsonSchemaEmitter.Emit(models.Run, source, name, media);
                models.Run.Json.Track(body.Required ? "JsonElement" : "JsonElement?");
            }
            else type = models.TypeOf(schema, name + "Request", true);
            bindings.Add(new("Input", "input", body.Required ? type : validator == null ? models.Run.Json.Track(Optional(type)) : Optional(type), schema, body.Required,
                body.Required ? "[FromBody]" : "[FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)]",
                null, media, Reader: IsJson(media) ? null : BodyCodecEmitter.Reader(media, content, schema, type, body.Required, body.Content.Keys, tuple),
                MediaChoices: body.Content.Keys.ToArray(), AdditionalValidation: extra, SchemaValidator: validator));
        }
    }

    internal static bool IsJson(string media) => media.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
        media.StartsWith("application/", StringComparison.OrdinalIgnoreCase) && media.EndsWith("+json", StringComparison.OrdinalIgnoreCase);

    internal static string Metadata(Binding body) =>
        $".Accepts<{(body.SchemaValidator == null ? body.Type.TrimEnd('?') : "JsonElement")}>({(!body.Required ? "true" : "false")}, {string.Join(", ", body.MediaChoices!.Select(Quote))})";

    internal static IEnumerable<string> Guards(Binding body)
    {
        if (body.Reader != null) yield break;
        // Endpoint metadata alone does not enforce a vendor-specific JSON media type.
        yield return $"if (http.Request.ContentType is {{ }} media && !string.Equals(media.Split(';')[0].Trim(), {Quote(body.Media!)}, StringComparison.OrdinalIgnoreCase)) return global::Microsoft.AspNetCore.Http.Results.StatusCode(415);";
        var nullable = AllowsNull(body.Schema) || body.Schema.OneOf?.Any(c => c.Type == JsonSchemaType.Null) == true ||
            body.Schema.AnyOf?.Any(c => c.Type == JsonSchemaType.Null) == true;
        const string present = "(http.Features.Get<global::Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>()?.CanHaveBody ?? http.Request.ContentLength > 0)";
        if (!body.Required && !nullable)
            yield return $"if (message.Input is null && {present}) return global::Microsoft.AspNetCore.Http.Results.BadRequest();";
        if (body.Required && nullable)
            yield return $"if (!{present}) return global::Microsoft.AspNetCore.Http.Results.BadRequest();";
    }
}
