using AutoStack.OpenAPIMediator.Generator.Emitters.Enums;
using AutoStack.OpenAPIMediator.Generator.Emitters.Polymorphism;
using AutoStack.OpenAPIMediator.Generator.Emitters.Models;

namespace AutoStack.OpenAPIMediator.Generator.Pipeline;

internal sealed class ModelPipeline(DocumentPipeline run)
{
    private readonly Dictionary<string, IOpenApiSchema> emitted = new(StringComparer.Ordinal);
    private readonly HashSet<IOpenApiSchema> expanding = [];
    private readonly Dictionary<string, string> parents = new();
    internal string Full(string name) => $"global::{run.Namespace}.Models.{name}";
    internal DocumentPipeline Run => run;

    internal static void CheckKeywords(IOpenApiSchema schema, string suggested)
    {
        if (schema is OpenApiSchemaReference reference)
            schema = reference.RecursiveTarget ?? throw new ContractError(3, $"Cannot resolve schema '{suggested}'.");
        if (schema.DynamicRef != null || schema.DependentRequired?.Count > 0 || schema.PatternProperties?.Count > 0 ||
            schema.Not != null || schema.UnrecognizedKeywords?.Count > 0 ||
            schema is OpenApiSchema native && (native.If != null || native.Then != null || native.Else != null ||
                native.PropertyNames != null || native.DependentSchemas?.Count > 0 ||
                native.Contains != null || native.MinContains != null || native.MaxContains != null ||
                !native.UnevaluatedProperties || native.UnevaluatedPropertiesSchema != null))
            throw new ContractError(210, $"Unsupported JSON Schema keyword on '{suggested}'.");
    }

    internal string TypeOf(IOpenApiSchema schema, string suggested, bool input)
    {
        run.Cancellation.ThrowIfCancellationRequested();
        if (schema is OpenApiSchemaReference reference)
        {
            if (!string.IsNullOrEmpty(reference.Reference.ExternalResource))
                throw new ContractError(4, "External schema references are disabled.");
            suggested = reference.Reference.Id ?? suggested;
            schema = reference.RecursiveTarget ?? throw new ContractError(3, $"Cannot resolve schema '{suggested}'.");
        }

        if (schema.ReadOnly && schema.WriteOnly) throw new ContractError(208, $"Conflicting directions on {suggested}.");
        CheckKeywords(schema, suggested);
        if (schema.OneOf?.Count > 0 && schema.AnyOf?.Count > 0 ||
            schema.Discriminator != null && !(schema.OneOf?.Count > 1 || schema.AnyOf?.Count > 1))
            throw new ContractError(204, $"Specify one set of alternatives on '{suggested}'.");
        if (schema.Minimum != null && schema.Maximum != null &&
            decimal.TryParse(schema.Minimum, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var min) &&
            decimal.TryParse(schema.Maximum, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var max) &&
            min > max)
            throw new ContractError(206, $"Minimum exceeds maximum on '{suggested}'.");
        if (schema.MinLength > schema.MaxLength || schema.MinItems > schema.MaxItems ||
            schema.MinProperties > schema.MaxProperties || schema.MultipleOf <= 0)
            throw new ContractError(206, $"Invalid constraints on '{suggested}'.");
        string name = Pascal(Options(schema, "name")["name"]?.GetValue<string>() ?? suggested);
        var kind = Kind(schema);
        var choices = schema.OneOf is { Count: > 0 } ? schema.OneOf : schema.AnyOf;
        string type;
        if (choices is { Count: > 0 })
        {
            var concrete = choices.Where(s => s.Type != JsonSchemaType.Null).ToArray();
            if (concrete.Length == 0) throw new ContractError(203, $"No concrete case for {name}.");
            if (concrete.Length > 1 && concrete.Any(AllowsNull))
                throw new ContractError(203, $"Use a separate null alternative on '{name}'.");
            if (schema.Discriminator == null && !expanding.Add(schema))
                throw new ContractError(207, $"Recursive union alias '{name}'.");
            try
            {
                type = concrete.Length == 1 ? TypeOf(concrete[0], name, input) :
                    Named(schema, name, () => UnionEmitter.Emit(this, name, schema, concrete, input));
            }
            finally { expanding.Remove(schema); }
            if (concrete.Length < choices.Count) type = Optional(type);
        }
        else if (schema.Enum is { Count: > 0 })
            type = Named(schema, name, () => EnumEmitter.Emit(name, schema));
        else if (kind == JsonSchemaType.Object && schema.AdditionalPropertiesAllowed &&
                 schema.AdditionalProperties == null && schema.Properties?.Count is null or 0 &&
                 schema.AllOf?.Count is null or 0 && schema.Required?.Count is null or 0)
            type = "Dictionary<string, JsonElement>";
        else if (schema.AllOf?.Count > 0 || schema.Properties?.Count > 0 ||
                 kind == JsonSchemaType.Object && schema.AdditionalProperties == null)
        {
            if (HasProjection(schema, new())) name += input ? "Input" : "Output";
            type = Named(schema, name, () => RecordEmitter.Emit(this, name, schema, input));
        }
        else if (kind == JsonSchemaType.Array || schema.AdditionalProperties != null)
        {
            if (!expanding.Add(schema)) throw new ContractError(207, $"Recursive collection alias '{name}'.");
            try
            {
                type = kind == JsonSchemaType.Array
                    ? TypeOf(schema.Items ?? throw new ContractError(200, $"Missing items on {name}."), name + "Item", input) + "[]"
                    : $"Dictionary<string, {TypeOf(schema.AdditionalProperties!, name + "Value", input)}>";
            }
            finally { expanding.Remove(schema); }
        }
        else
        {
            type = kind switch
            {
                JsonSchemaType.String => schema.Format switch
                {
                    "uuid" => "Guid", "date" => "DateOnly", "date-time" => "DateTimeOffset",
                    "time" => "TimeOnly", "uri" or "uri-reference" => "Uri", "byte" => "byte[]",
                    "binary" => throw new ContractError(200, "Opt out of binary operations."),
                    null or "" or "email" or "password" => "string",
                    _ when Emitters.Validation.FormatEmitter.Body(schema.Format) != null => "string",
                    _ => UnknownFormat(schema.Format)
                },
                JsonSchemaType.Boolean => "bool",
                JsonSchemaType.Integer => schema.Format == "int32" ? "int" : "long",
                JsonSchemaType.Number => schema.Format switch
                {
                    "float" => "float", "decimal" => "decimal", _ => "double"
                },
                0 when schema.Type == null => "JsonElement",
                _ => throw new ContractError(200, $"Unsupported type for '{name}'.")
            };
        }
        return run.Json.Track(AllowsNull(schema) ? Optional(type) : type);
    }

    private string UnknownFormat(string format)
    {
        run.Report(209, $"Format '{format}' is treated as a string.", format);
        return "string";
    }

    private static bool HasProjection(IOpenApiSchema s, HashSet<IOpenApiSchema> seen)
    {
        if (!seen.Add(s)) return false;
        if (s.Properties?.Values.Any(p => p.ReadOnly || p.WriteOnly || HasProjection(p, seen)) == true) return true;
        return s.Items != null && HasProjection(s.Items, seen) ||
            s.AdditionalProperties != null && HasProjection(s.AdditionalProperties, seen) ||
            s.AllOf?.Any(p => HasProjection(p, seen)) == true;
    }

    internal string Named(IOpenApiSchema schema, string name, Func<string> emit)
    {
        if (emitted.TryGetValue(name, out var existing))
        {
            if (!ReferenceEquals(existing, schema)) throw new ContractError(201, $"Duplicate model '{name}'.");
            return Full(name);
        }
        emitted.Add(name, schema);
        run.Claim(201, Full(name));
        if (schema.Enum?.Count > 0 || (schema.Discriminator == null &&
            (schema.OneOf?.Count > 1 || schema.AnyOf?.Count > 1)))
            run.Json.ValueType(Full(name));
        var source = emit();
        if (run.Wants("Models")) run.Add("Models", name, source);
        return run.Json.Track(Full(name));
    }

    internal void Derive(string child, string parent)
    {
        if (parents.TryGetValue(child, out var old) && old != parent)
            throw new ContractError(204, $"Case '{child}' has multiple union parents.");
        parents[child] = parent;
    }
}
