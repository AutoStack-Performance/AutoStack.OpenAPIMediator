using AutoStack.OpenAPIMediator.Generator.Emitters.Models;
using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Multipart;

// Adapt request-scoped IFormFile objects at the HTTP boundary. The generated
// contract exposes file metadata and an opener, independent of ASP.NET Core.
internal static class FileFormEmitter
{
    private static bool IsFile(IOpenApiSchema p) => p.Format == "binary" ||
        Kind(p) == JsonSchemaType.Array && p.Items?.Format == "binary";

    internal static bool TryBind(ModelPipeline models, string name, IOpenApiMediaType content, bool required, List<Binding> bindings)
    {
        if (content.Schema is not { } schema || schema.Properties?.Values.Any(IsFile) != true) return false;
        var files = RecordEmitter.Properties(schema, true).Where(p => IsFile(p.Schema)).ToArray();
        var source = (schema as OpenApiSchemaReference)?.RecursiveTarget ?? schema;
        var fields = (OpenApiSchema)source.CreateShallowCopy();
        fields.Properties = schema.Properties.Where(p => !IsFile(p.Value)).ToDictionary(p => p.Key, p => p.Value);
        fields.Required = new HashSet<string>((schema.Required ?? new HashSet<string>()).Where(fields.Properties.ContainsKey));
        fields.MinProperties = fields.MaxProperties = null;
        var model = name + "Form";
        var file = name + "File";
        var fileType = models.Full(file);
        var args = new List<string>();
        var members = new List<string>();
        var lines = new List<string>();
        var names = new HashSet<string> { "Fields", model };
        string? fieldsType = null;
        if (fields.Properties.Count > 0)
        {
            fieldsType = models.TypeOf(fields, model + "Fields", true);
            members.Add(fieldsType + " Fields");
            args.Add("metadata");
            lines.Add(FormValueEmitter.Object(fields, "form", "node", content.Encoding));
            lines.Add($"var metadata = node.Deserialize<{fieldsType}>(WireJson.Info<{fieldsType}>()) ?? throw new JsonException();");
        }
        else if (!schema.AdditionalPropertiesAllowed) lines.Add("if (form.Count != 0) throw new JsonException();");
        if (!schema.AdditionalPropertiesAllowed)
            lines.Add("if (form.Files.Any(f => " + string.Join(" && ", files.Select(p => "f.Name != " + Quote(p.Wire))) + ")) throw new JsonException();");
        if (schema.MinProperties != null || schema.MaxProperties != null)
        {
            lines.Add("var count = form.Keys.Concat(form.Files.Select(f => f.Name)).Distinct(StringComparer.Ordinal).Count();");
            if (schema.MinProperties != null) lines.Add($"if (count < {schema.MinProperties}) throw new JsonException();");
            if (schema.MaxProperties != null) lines.Add($"if (count > {schema.MaxProperties}) throw new JsonException();");
        }
        foreach (var (wire, property, mandatory) in files)
        {
            var member = Pascal(wire);
            if (!names.Add(member)) throw new ContractError(201, $"Duplicate form field {member}.");
            var local = "parts" + member;
            var many = Kind(property) == JsonSchemaType.Array;
            var item = many ? property.Items! : property;
            var key = Quote(wire);
            var type = fileType + (many ? "[]" : "");
            members.Add((mandatory ? type : Optional(type)) + " " + member);
            lines.Add($"if (form.ContainsKey({key})) throw new JsonException();");
            lines.Add($"var {local} = form.Files.Where(f => f.Name == {key}).ToArray();");
            if (!many) lines.Add($"if ({local}.Length > 1) throw new JsonException();");
            if (mandatory) lines.Add($"if ({local}.Length == 0) throw new JsonException();");
            if (property.MinItems != null) lines.Add($"if ({local}.Length > 0 && {local}.Length < {property.MinItems}) throw new JsonException();");
            if (property.MaxItems != null) lines.Add($"if ({local}.Length > {property.MaxItems}) throw new JsonException();");
            if (item.MinLength != null) lines.Add($"if ({local}.Any(f => f.Length < {item.MinLength})) throw new JsonException();");
            if (item.MaxLength != null) lines.Add($"if ({local}.Any(f => f.Length > {item.MaxLength})) throw new JsonException();");
            if (content.Encoding?.TryGetValue(wire, out var enc) == true && enc.ContentType is { } allowed)
            {
                var checks = allowed.Split(',').Select(t => $"!string.Equals(f.ContentType.Split(';')[0].Trim(), {Quote(t.Trim())}, StringComparison.OrdinalIgnoreCase)");
                lines.Add($"if ({local}.Any(f => {string.Join(" && ", checks)})) throw new JsonException();");
            }
            var expression = many ? local + ".Select(Adapt).ToArray()" : "Adapt(" + local + "[0])";
            args.Add(mandatory ? expression : $"{local}.Length == 0 ? null : {expression}");
        }
        models.Run.Claim(201, models.Full(model));
        models.Run.Claim(201, fileType);
        if (models.Run.Wants("Models"))
            models.Run.Add("Models", model, $$"""
                public sealed partial record {{file}}(string FileName, string ContentType, long Length, Func<global::System.IO.Stream> OpenReadStream);
                public sealed partial record {{model}}({{string.Join(", ", members)}});
                """);
        var input = required ? models.Full(model) : Optional(models.Full(model));
        var reader = $$"""
            {{input}} boundInput;
            if (!(http.Features.Get<global::Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>()?.CanHaveBody ?? http.Request.ContentLength > 0))
            {
                {{(required ? "return global::Microsoft.AspNetCore.Http.Results.BadRequest();" : "boundInput = null;")}}
            }
            else
            {
                if (!string.Equals(http.Request.ContentType?.Split(';')[0].Trim(), "multipart/form-data", StringComparison.OrdinalIgnoreCase))
                    return global::Microsoft.AspNetCore.Http.Results.StatusCode(415);
                try
                {
                    static {{fileType}} Adapt(global::Microsoft.AspNetCore.Http.IFormFile part) =>
                        new(part.FileName, part.ContentType, part.Length, part.OpenReadStream);
                    var form = await http.Request.ReadFormAsync(ct);
                    {{string.Join("\n", lines)}}
                    boundInput = new {{models.Full(model)}}({{string.Join(", ", args)}});
                }
                catch (Exception ex) when (ex is JsonException or global::System.IO.InvalidDataException or global::System.IO.IOException or FormatException)
                {
                    return global::Microsoft.AspNetCore.Http.Results.BadRequest();
                }
            }
            """;
        bindings.Add(new("Input", "input", input, fields, required, "", null, "multipart/form-data",
            Reader: reader, MediaChoices: ["multipart/form-data"], FileFields: fieldsType ?? ""));
        return true;
    }
}
