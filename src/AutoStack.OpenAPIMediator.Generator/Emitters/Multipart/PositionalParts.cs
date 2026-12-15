using System.Text.Json.Nodes;
using Microsoft.OpenApi.Reader;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Multipart;

// prefixItems is exposed as a JSON keyword by Microsoft.OpenApi. Read each
// fragment against the original document so local component references still work.
internal sealed record PositionalParts(IOpenApiSchema Model, IOpenApiSchema[] Prefix, IOpenApiSchema? Rest, int? Maximum)
{
    internal static PositionalParts? Create(IOpenApiSchema schema, OpenApiDocument document)
    {
        if (schema.UnrecognizedKeywords?.TryGetValue("prefixItems", out var raw) != true) return null;
        if (raw is not JsonArray { Count: > 0 } fields || fields.Count > 128 ||
            schema.UnrecognizedKeywords.Count != 1 || schema.UniqueItems == true || schema.MinItems > schema.MaxItems)
            throw new ContractError(105, "Invalid positional multipart schema.");
        var model = new OpenApiSchema
        {
            Type = JsonSchemaType.Object, AdditionalPropertiesAllowed = false,
            Properties = new Dictionary<string, IOpenApiSchema>(), Required = new HashSet<string>()
        };
        var prefix = new List<IOpenApiSchema>();
        var reader = new OpenApiJsonReader();
        foreach (var field in fields)
        {
            if (field is not JsonObject node) throw new ContractError(105, "Use a schema object for each multipart position.");
            // Read through a media type so the reader can return either a reference or an inline schema.
            var fragment = new JsonObject { ["schema"] = node.DeepClone() };
            var item = reader.ReadFragment<OpenApiMediaType>(fragment, OpenApiSpecVersion.OpenApi3_2, document, out var diagnostic)?.Schema;
            if (item == null || diagnostic.Errors.Count > 0) throw new ContractError(105, "Invalid multipart prefixItems.");
            prefix.Add(item);
            var key = "part" + prefix.Count;
            model.Properties.Add(key, item);
            if (schema.MinItems >= prefix.Count) model.Required.Add(key);
        }
        var rest = schema.MaxItems <= fields.Count ? null : schema.Items;
        if (rest == null && !(schema.MaxItems <= fields.Count))
            throw new ContractError(105, "Supply items or bound the multipart tuple with maxItems.");
        if (rest != null)
        {
            model.Properties.Add("remaining", new OpenApiSchema
            {
                Type = JsonSchemaType.Array, Items = rest,
                MinItems = Math.Max(0, (schema.MinItems ?? 0) - fields.Count), MaxItems = schema.MaxItems - fields.Count
            });
            model.Required.Add("remaining");
        }
        return new(model, prefix.ToArray(), rest, schema.MaxItems);
    }
}
