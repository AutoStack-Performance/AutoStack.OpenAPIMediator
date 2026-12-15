using AutoStack.OpenAPIMediator.Generator.Emitters.Streaming;
using AutoStack.OpenAPIMediator.Generator.Emitters.Multipart;
using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Emitters.Xml;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.RequestBody;

internal static class BodyCodecEmitter
{
    internal static string Reader(string media, IOpenApiMediaType content, IOpenApiSchema schema, string type, bool required, ICollection<string> choices, PositionalParts? tuple)
    {
        var allowed = string.Join(" || ", choices.Select(key =>
            $"string.Equals(requestMedia, {Quote(key)}, StringComparison.OrdinalIgnoreCase)"));
        var decode = media switch
        {
            "text/plain" when type == "string" =>
                "using var textBody = new global::System.IO.StreamReader(http.Request.Body, new global::System.Text.UTF8Encoding(false, true), false, leaveOpen: true); var decoded = JsonValue.Create(await textBody.ReadToEndAsync(ct));",
            "application/x-www-form-urlencoded" =>
                "var form = await http.Request.ReadFormAsync(ct);\n" + FormValueEmitter.Object(schema, "form", "decoded", content.Encoding),
            _ when media.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) => new MultipartEmitter().Read(content, schema, tuple),
            _ when StreamEmitter.IsSequence(media) => choices.Contains("text/event-stream") && choices.Count > 1
                ? throw new ContractError(105, "Use separate event and JSON uploads.")
                : SequenceReaderEmitter.Read(media == "text/event-stream", type),
            _ when XmlEmitter.Accepts(media) => new XmlEmitter(true).Read(schema),
            _ => throw new ContractError(105, $"Unsupported body '{media}'.")
        };
        var convert = StreamEmitter.IsSequence(media) ? "decoded.ToArray()" : $"decoded.Deserialize<{type}>(WireJson.Info<{type}>())!";
        string missing = required ? "return global::Microsoft.AspNetCore.Http.Results.BadRequest();" : "boundInput = null;";
        return $$"""
            {{(required ? type : Optional(type))}} boundInput;
            if (!(http.Features.Get<global::Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>()?.CanHaveBody ?? http.Request.ContentLength > 0))
            {
                {{missing}}
            }
            else
            {
                var requestMedia = http.Request.ContentType?.Split(';')[0].Trim();
                if (!({{allowed}}))
                    return global::Microsoft.AspNetCore.Http.Results.StatusCode(415);
                try
                {
                    {{decode}}
                    boundInput = {{convert}};
                }
                catch (Exception invalid) when (invalid is JsonException or global::System.Xml.XmlException or
                    InvalidOperationException or FormatException or global::System.IO.InvalidDataException or
                    global::System.Text.DecoderFallbackException or global::System.IO.IOException)
                {
                    return global::Microsoft.AspNetCore.Http.Results.BadRequest();
                }
            }
            """;
    }
}
