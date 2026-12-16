using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AutoStack.OpenAPIMediator.Generator.Pipeline;

internal sealed record ExternalModel(string Name, string Type, Location Location, IOpenApiSchema Schema, bool Input)
{
    internal static bool Valid(string type)
    {
        // Accept only closed, fully qualified named types. Never splice arbitrary syntax into generated source.
        if (type.Length == 0 || type.Any(c => !char.IsLetterOrDigit(c) && c is not ('.' or '_' or '<' or '>' or ',' or ' ')))
            return false;
        var node = SyntaxFactory.ParseTypeName(type);
        return !node.ContainsDiagnostics && IsNamed(node);
    }

    private static bool IsNamed(TypeSyntax syntax) => syntax is QualifiedNameSyntax qualified &&
        !qualified.Left.DescendantNodesAndSelf().OfType<GenericNameSyntax>().Any() &&
        (qualified.Right is not GenericNameSyntax generic || generic.TypeArgumentList.Arguments.All(IsNamed));

    private static INamedTypeSymbol? Resolve(Compilation compilation, QualifiedNameSyntax syntax)
    {
        var name = syntax.Left.WithoutTrivia().ToString() + "." + syntax.Right.Identifier.ValueText;
        if (syntax.Right is not GenericNameSyntax generic) return compilation.GetTypeByMetadataName(name);
        var arguments = new List<ITypeSymbol>();
        foreach (var node in generic.TypeArgumentList.Arguments)
        {
            var arg = Resolve(compilation, (QualifiedNameSyntax)node);
            if (arg == null || arg.DeclaredAccessibility != Accessibility.Public) return null;
            arguments.Add(arg);
        }
        return compilation.GetTypeByMetadataName(name + "`" + arguments.Count)?.Construct(arguments.ToArray());
    }

    internal void Validate(SourceProductionContext output, Compilation compilation)
    {
        void Error(string detail) => output.ReportDiagnostic(Issue(200, $"External schema '{Name}' ({Type}): {detail}", Location));
        var symbol = Resolve(compilation, (QualifiedNameSyntax)SyntaxFactory.ParseTypeName(Type));
        if (Schema.Enum is { Count: > 0 })
        {
            if (symbol is not { DeclaredAccessibility: Accessibility.Public, TypeKind: TypeKind.Enum })
            {
                Error("expected a public enum.");
                return;
            }
            var numeric = Kind(Schema) == JsonSchemaType.Integer;
            var converter = symbol.GetAttributes().Any(a =>
                a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonConverterAttribute");
            if (converter == numeric)
                Error(numeric ? "numeric enums must use the default integer representation." :
                    "string enums require an explicit JSON converter for their wire labels.");
            var fields = symbol.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).ToArray();
            var literals = Schema.Enum.Where(v => v != null && !JsonNullSentinel.IsJsonNullSentinel(v))
                .Select(v => numeric ? v!.ToJsonString() : v!.GetValue<string>()).ToArray();
            if (fields.Length != literals.Length || fields.Select(f => f.ConstantValue).Distinct().Count() != fields.Length)
                Error("the enum must declare exactly one field per wire value.");
            foreach (var literal in literals)
            {
                output.CancellationToken.ThrowIfCancellationRequested();
                if (numeric)
                {
                    if (!fields.Any(f => Convert.ToString(f.ConstantValue, System.Globalization.CultureInfo.InvariantCulture) == literal))
                        Error($"missing integer value {literal}.");
                    continue;
                }
                var field = fields.FirstOrDefault(f => f.Name == Emitters.Enums.EnumEmitter.Member(literal, false));
                var wire = field?.GetAttributes().FirstOrDefault(a =>
                    a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonStringEnumMemberNameAttribute")
                    ?.ConstructorArguments.FirstOrDefault().Value as string ?? field?.Name;
                if (wire != literal) Error($"missing enum member with wire label '{literal}'.");
            }
            return;
        }
        if (symbol is not { DeclaredAccessibility: Accessibility.Public, TypeKind: TypeKind.Class, IsAbstract: false })
        {
            Error("expected an accessible concrete class and resolvable generic arguments.");
            return;
        }
        ValidateObject(symbol, Error, output.CancellationToken, new());
    }

    private void ValidateObject(INamedTypeSymbol symbol, Action<string> error, CancellationToken cancellation,
        HashSet<(IOpenApiSchema, string)> visited)
    {
        if (!visited.Add((Schema, symbol.ToDisplayString()))) return;
        void Error(string detail) => error($"{symbol.ToDisplayString()}: {detail}");
        var properties = PublicProperties(symbol).ToArray();
        var constructors = symbol.InstanceConstructors.Where(c => c.DeclaredAccessibility == Accessibility.Public).ToArray();
        var marked = constructors.Where(c => c.GetAttributes().Any(a =>
            a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonConstructorAttribute")).ToArray();
        var selected = marked.Length == 0
            ? constructors.FirstOrDefault(c => c.Parameters.Length == 0) ?? (constructors.Length == 1 ? constructors[0] : null)
            : marked.Length == 1 ? marked[0] : null;
        if (Input)
        {
            if (selected == null) Error("no unambiguous public JSON constructor.");
            else foreach (var parameter in selected.Parameters)
            {
                if (!properties.Any(p => string.Equals(p.Name, parameter.Name, StringComparison.OrdinalIgnoreCase) &&
                    !Ignored(p) && SymbolEqualityComparer.Default.Equals(p.Type, parameter.Type)))
                    Error($"unbound constructor parameter {parameter.Name}.");
            }
        }
        var allowed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in Schema.Properties!)
        {
            cancellation.ThrowIfCancellationRequested();
            if (Input ? pair.Value.ReadOnly : pair.Value.WriteOnly) continue;
            var name = Pascal(pair.Key);
            allowed.Add(name);
            var property = properties.FirstOrDefault(p => p.Name == name);
            if (property == null)
            {
                Error($"missing public member {name}.");
                continue;
            }
            var wire = property.GetAttributes().FirstOrDefault(a =>
                a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonPropertyNameAttribute")
                ?.ConstructorArguments.FirstOrDefault().Value as string ?? System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(name);
            if (wire != pair.Key || Ignored(property)) Error($"incompatible JSON name or visibility on {name}.");
            if (Input && property.SetMethod?.DeclaredAccessibility != Accessibility.Public &&
                selected?.Parameters.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) &&
                    SymbolEqualityComparer.Default.Equals(p.Type, property.Type)) != true)
                Error($"no setter or constructor parameter for {name}.");
            var required = Schema.Required?.Contains(pair.Key) == true;
            if (Input && !required && (property.IsRequired || property.GetAttributes().Any(a =>
                    a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonRequiredAttribute")))
                Error($"optional property {name} cannot be a required JSON member.");
            var value = property.Type;
            var nullable = value.NullableAnnotation == NullableAnnotation.Annotated;
            if (value is INamedTypeSymbol named && named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            {
                value = named.TypeArguments[0];
                nullable = true;
            }
            if (required && (value.IsValueType || value.NullableAnnotation != NullableAnnotation.None) &&
                nullable != AllowsNull(pair.Value)) Error($"incompatible nullability on {name}.");
            if (!Matches(pair.Value, value, error, cancellation, visited)) Error($"incompatible property type on {name}.");
        }
        foreach (var property in properties)
            if (!allowed.Contains(property.Name) && !Ignored(property)) Error($"unexpected public member {property.Name}.");
    }

    private static IEnumerable<IPropertySymbol> PublicProperties(INamedTypeSymbol symbol)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (INamedTypeSymbol? current = symbol; current != null; current = current.BaseType)
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
                if (!property.IsStatic && !property.IsIndexer && property.GetMethod?.DeclaredAccessibility == Accessibility.Public &&
                    names.Add(property.Name))
                    yield return property;
    }

    private static bool Ignored(IPropertySymbol property) => property.GetAttributes().Any(a =>
        a.AttributeClass?.ToDisplayString() == "System.Text.Json.Serialization.JsonIgnoreAttribute" &&
        (a.NamedArguments.Length == 0 || a.NamedArguments.Any(p => p.Key == "Condition" && p.Value.Value is 1)));

    private bool Matches(IOpenApiSchema schema, ITypeSymbol type, Action<string> error, CancellationToken cancellation,
        HashSet<(IOpenApiSchema, string)> visited) => Kind(schema) switch
    {
        JsonSchemaType.Boolean => type.SpecialType == SpecialType.System_Boolean,
        JsonSchemaType.Integer => type.SpecialType == (schema.Format == "int32" ? SpecialType.System_Int32 : SpecialType.System_Int64),
        JsonSchemaType.Number => type.SpecialType == (schema.Format switch
        {
            "float" => SpecialType.System_Single, "decimal" => SpecialType.System_Decimal, _ => SpecialType.System_Double
        }),
        JsonSchemaType.String when schema.Format == "uuid" => type.ToDisplayString() == "System.Guid",
        JsonSchemaType.String when schema.Format == "date" => type.ToDisplayString() == "System.DateOnly",
        JsonSchemaType.String when schema.Format == "date-time" => type.ToDisplayString() == "System.DateTimeOffset",
        JsonSchemaType.String when schema.Format is "uri" or "uri-reference" => type.ToDisplayString() == "System.Uri",
        JsonSchemaType.String => type.SpecialType == SpecialType.System_String,
        JsonSchemaType.Array => schema.Items != null && (type is IArrayTypeSymbol a
            ? a.Rank == 1 && Matches(schema.Items, a.ElementType, error, cancellation, visited) : type.AllInterfaces.Concat([type]).OfType<INamedTypeSymbol>()
                .Any(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T &&
                    Matches(schema.Items, i.TypeArguments[0], error, cancellation, visited))),
        JsonSchemaType.Object => MatchesObject(schema, type, error, cancellation, visited),
        _ => false
    };

    private bool MatchesObject(IOpenApiSchema schema, ITypeSymbol type, Action<string> error,
        CancellationToken cancellation, HashSet<(IOpenApiSchema, string)> visited)
    {
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: false,
                SpecialType: SpecialType.None, DeclaredAccessibility: Accessibility.Public } nested) return false;
        if (schema is OpenApiSchemaReference reference && reference.RecursiveTarget is { } target) schema = target;
        if (schema.Properties == null) return false;
        // A recursive schema must return to the same closed CLR shape.
        if (visited.Any(v => ReferenceEquals(v.Item1, schema) && v.Item2 != nested.ToDisplayString())) return false;
        (this with { Schema = schema }).ValidateObject(nested, error, cancellation, visited);
        return true;
    }
}
