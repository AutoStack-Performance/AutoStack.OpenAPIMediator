using AutoStack.OpenAPIMediator.Generator.Emitters.Enums;
using AutoStack.OpenAPIMediator.Generator.Emitters.Polymorphism;
using AutoStack.OpenAPIMediator.Generator.Emitters.Models;

namespace AutoStack.OpenAPIMediator.Generator.Pipeline;

internal sealed class ModelPipeline(DocumentPipeline run)
{
    private readonly Dictionary<string, IOpenApiSchema> emitted = new(StringComparer.Ordinal);
    private readonly HashSet<IOpenApiSchema> expanding = [];
    private readonly Dictionary<string, string> parents = new();
    private readonly Dictionary<string, (string Id, string Namespace)> shared = new(StringComparer.Ordinal);
    private (string Id, string Namespace)? owner;
    internal string Full(string name) => shared.TryGetValue(name, out var mapped)
        ? $"global::{mapped.Namespace}.{name}" : $"global::{run.Namespace}.Models.{name}";
    internal DocumentPipeline Run => run;
    internal IEnumerable<KeyValuePair<string, IOpenApiSchema>> EnumModels =>
        emitted.Where(pair => pair.Value.Enum is { Count: > 0 });
    internal List<(string Name, string Wire, IOpenApiSchema Schema, bool Nullable)> MemberMetadata { get; } = [];
    internal List<(string Parent, string Key, string Tag, string Child, bool AnyOf)> UnionMetadata { get; } = [];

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
        // Anonymous children belong to the declaring component. A reference starts a
        // separate ownership scope, even when the referenced component is not shared.
        var previous = owner;
        if (schema is OpenApiSchemaReference reference)
        {
            owner = reference.Reference.Id is { } id && run.Conventions.SchemaNamespace(id) is { } ns
                ? (id, ns) : null;
        }
        try { return Resolve(schema, suggested, input); }
        finally { owner = previous; }
    }

    private string Resolve(IOpenApiSchema schema, string suggested, bool input)
    {
        run.Cancellation.ThrowIfCancellationRequested();
        string? component = null;
        if (schema is OpenApiSchemaReference reference)
        {
            component = reference.Reference.Id;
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
        if (run.Conventions.External(component ?? suggested) is { } external)
        {
            var mappedEnum = schema.Enum is { Count: > 0 } && Kind(schema) is JsonSchemaType.Integer or JsonSchemaType.String;
            if ((!mappedEnum && (Kind(schema) != JsonSchemaType.Object || schema.Properties == null)) || schema.Discriminator != null ||
                schema.OneOf?.Count > 0 || schema.AnyOf?.Count > 0 || schema.AllOf?.Count > 0 || schema.AdditionalProperties != null)
                throw new ContractError(200, $"External model '{suggested}' requires a declared object, integer enum or string enum.");
            if (mappedEnum) _ = EnumEmitter.Emit(name, schema);
            run.External(component ?? suggested, external, schema, input);
            return run.Json.Track("global::" + external + (AllowsNull(schema) ? "?" : ""));
        }
        if (owner is { } mapping && (component != null || schema.Enum?.Count > 0 ||
            schema.Properties != null || schema.OneOf?.Count > 0 || schema.AnyOf?.Count > 0 || schema.AllOf?.Count > 0))
        {
            if (shared.TryGetValue(name, out var existing) && existing.Id != mapping.Id)
                throw new ContractError(201, $"Ambiguous shared schema '{mapping.Id}'.");
            shared[name] = mapping;
        }
        var kind = Kind(schema);
        var choices = schema.OneOf is { Count: > 0 } ? schema.OneOf : schema.AnyOf;
        if (AnnotatedUnion(schema) is { } union)
            return TypeOf(union, name, input);
        // Inline response properties often wrap a named object solely to carry annotations.
        // Keep named aliases and wrappers with their own object constraints distinct.
        if (!input && component == null && kind is 0 or JsonSchemaType.Object &&
            schema.AllOf is { Count: 1 } && schema.AllOf[0] is OpenApiSchemaReference model &&
            Kind(model) == JsonSchemaType.Object && model.Properties?.Count > 0 && model.Discriminator == null &&
            model.OneOf == null && model.AnyOf == null && schema.Properties == null && schema.Required?.Count is not > 0 &&
            schema.AdditionalProperties == null && schema.AdditionalPropertiesAllowed &&
            schema.MinProperties == null && schema.MaxProperties == null && schema.Discriminator == null &&
            schema.Enum == null && choices == null && schema.Format == null && Options(schema, "name")["name"] == null)
        {
            var referenced = TypeOf(model, name, input);
            return AllowsNull(schema) ? run.Json.Track(Optional(referenced)) : referenced;
        }
        // OpenAPI 3.0 uses a one-element allOf to attach annotations to a scalar reference.
        if (schema.AllOf is { Count: 1 } && schema.AllOf[0] is OpenApiSchemaReference scalar &&
            Kind(scalar) is JsonSchemaType.String or JsonSchemaType.Integer or JsonSchemaType.Boolean or JsonSchemaType.Number &&
            (kind == 0 || kind == Kind(scalar)) && (schema.Format == null || schema.Format == scalar.Format ||
                (schema.Format == "uuid" && Kind(scalar) == JsonSchemaType.String && scalar.Format == null && scalar.Enum == null)) &&
            schema.Properties == null && schema.Enum == null && choices == null)
        {
            var underlying = schema.Format == "uuid" && scalar.Format == null ? "Guid" : TypeOf(scalar, name, input);
            return run.Json.Track(AllowsNull(schema) ? Optional(underlying) : underlying);
        }
        string type;
        if (choices is { Count: > 0 })
        {
            var concrete = choices.Where(s => s.Type != JsonSchemaType.Null).ToArray();
            if (concrete.Length == 0) throw new ContractError(203, $"No concrete case for {name}.");
            if (concrete.Length > 1 && concrete.Any(AllowsNull))
                throw new ContractError(203, $"Use a separate null alternative on '{name}'.");
            if (schema.Discriminator == null && !expanding.Add(schema))
            {
                if (concrete.Length > 1 && concrete.All(c => Kind(c) == JsonSchemaType.Object) &&
                    emitted.TryGetValue(name, out var current) && ReferenceEquals(current, schema))
                    return run.Json.Track(AllowsNull(schema) || concrete.Length < choices.Count ? Optional(Full(name)) : Full(name));
                throw new ContractError(207, $"Recursive union alias '{name}'.");
            }
            try
            {
                type = concrete.Length == 1 ? TypeOf(concrete[0], name, input) :
                    Named(schema, name, () => run.Json.WithTracking(true,
                        () => UnionEmitter.Emit(this, name, schema, concrete, input)));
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

    // TypeSpec uses allOf around a reference when a property has its own description.
    // Flattening a union into a record here would silently lose its discriminator and cases.
    internal static OpenApiSchemaReference? AnnotatedUnion(IOpenApiSchema schema)
    {
        if (schema.AllOf is not { Count: 1 } || schema.AllOf[0] is not OpenApiSchemaReference reference ||
            reference.Discriminator is null || reference.OneOf?.Count is not > 1) return null;
        if (schema.Properties != null || schema.Required?.Count > 0 || schema.AdditionalProperties != null ||
            schema.MinProperties != null || schema.MaxProperties != null || schema.Enum != null ||
            schema.OneOf != null || schema.AnyOf != null || schema.Discriminator != null || AllowsNull(schema) ||
            Kind(schema) is not (0 or JsonSchemaType.Object))
            throw new ContractError(204, $"Unsupported constraints on allOf union '{reference.Reference.Id}'.");
        return reference;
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
        if (schema.Enum?.Count > 0 || (schema.Discriminator == null &&
            (schema.OneOf?.Count > 1 || schema.AnyOf?.Count > 1)))
            run.Json.ValueType(Full(name));
        var source = emit();
        if (shared.TryGetValue(name, out var mapping)) run.ClaimSchema(Full(name), mapping.Id, source);
        else run.Claim(201, Full(name));
        if (run.Wants("Models")) run.Add("Models", name, source, targetNamespace: mapping.Namespace);
        // Explicit enum names disambiguate nested application enums with the
        // same simple name when both are reachable through other roots.
        return schema.Enum is { Count: > 0 }
            ? run.Json.WithTracking(true, () => run.Json.Track(Full(name)))
            : run.Json.Track(Full(name));
    }

    internal void Derive(string child, string parent)
    {
        if (parents.TryGetValue(child, out var old) && old != parent)
            throw new ContractError(204, $"Case '{child}' has multiple union parents.");
        parents[child] = parent;
    }
}
