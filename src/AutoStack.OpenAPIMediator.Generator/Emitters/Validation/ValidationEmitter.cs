using System.Globalization;
using System.Text.RegularExpressions;
using AutoStack.OpenAPIMediator.Generator.Emitters.Models;
using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Validation;

// Generate local functions, one per reachable input shape. Recursion follows the object at request time.
internal sealed class ValidationEmitter(ModelPipeline models)
{
    private readonly Dictionary<string, string> methods = new(StringComparer.Ordinal);
    private readonly List<string> functions = [];
    private int index;
    private int checks;

    internal string Emit(List<Binding> parameters, bool streamItem = false)
    {
        var calls = new List<string>();
        foreach (var p in parameters)
        {
            if (p.Alternatives != null)
            {
                foreach (var pair in p.Alternatives)
                {
                    var part = pair.Value;
                    if (part.StreamUpload || part.SchemaValidator != null || part.FileFields == "" ||
                        part.Type.TrimEnd('?') == Streaming.BinaryEmitter.Type) continue;
                    var variable = "variant" + index++;
                    var access = variable + (part.FileFields == null ? ".Body" : ".Body.Fields");
                    var lines = new List<string>();
                    Validate(lines, part.Schema, access, Quote(""), part.FileFields ?? part.Type, "0");
                    if (part.AdditionalValidation != null)
                        Validate(lines, part.AdditionalValidation, access, Quote(""), part.Type, "0");
                    if (lines.Count > 0) calls.Add($"if (message.Input is {pair.Key} {variable}) {{ {string.Join("\n", lines)} }}");
                }
                continue;
            }
            if (p.StreamUpload || p.Type.TrimEnd('?') == Streaming.BinaryEmitter.Type) continue;
            if (p.SchemaValidator != null) continue;
            if (p.FileFields is { } fields)
            {
                if (fields.Length != 0) Validate(calls, p.Schema, "message.Input?.Fields", Quote(""), fields, "0");
                continue;
            }
            var path = Quote(p.Media == null ? p.Wire : "");
            Validate(calls, p.Schema, streamItem ? "currentItem" : "message." + p.Name, path, p.Type, "0");
            if (p.AdditionalValidation != null)
                Validate(calls, p.AdditionalValidation, "message." + p.Name, path, p.Type, "0");
        }
        if (checks == 0) return "";
        return $$"""
            Dictionary<string, string[]>? errors = null;
            void Invalid(string key, string reason)
            {
                errors ??= new(StringComparer.Ordinal);
                if (errors.Count < 100) errors.TryAdd(key.Length == 0 ? "input" : key, [reason]);
            }
            {{string.Join("\n", functions)}}
            {{string.Join("\n", calls)}}
            if (errors != null) {{(streamItem ? "throw new JsonException();" : "return EndpointRegistration.ValidationError(http, errors);")}}
            """;
    }

    private void Validate(List<string> output, IOpenApiSchema schema, string expression, string path, string type, string depth)
    {
        if (ModelPipeline.AnnotatedUnion(schema) is { } union)
        {
            Validate(output, union, expression, path, type, depth);
            return;
        }
        if (schema.AllOf is { Count: 1 } && schema.AllOf[0] is OpenApiSchemaReference scalar &&
            Kind(scalar) is JsonSchemaType.String or JsonSchemaType.Integer or JsonSchemaType.Boolean or JsonSchemaType.Number)
        {
            Validate(output, scalar, expression, path, type, depth);
            return;
        }
        var value = "v" + index++;
        var lines = new List<string>();
        void Check(string condition, string message)
        {
            lines.Add($"if ({condition}) Invalid({path}, {Quote(message)});");
            checks++;
        }
        bool floating = type.TrimEnd('?') is "double" or "float";
        string number = floating ? $"(double){value}" : $"Convert.ToDecimal({value}, CultureInfo.InvariantCulture)";
        void Bound(string? raw, string op)
        {
            if (raw == null) return;
            if (!decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var bound))
                throw new ContractError(206, "Numeric constraint outside decimal range.");
            Check($"{number} {op} {bound.ToString(CultureInfo.InvariantCulture)}{(floating ? "D" : "m")}", "Value outside allowed range.");
        }

        if (type.TrimEnd('?') == "Uri" && schema.Format == "uri")
            Check($"!{value}.IsAbsoluteUri || !{value}.IsWellFormedOriginalString()", "Expected an absolute URI.");
        if (type.TrimEnd('?') == "Uri" && schema.Format == "uri-reference")
            Check($"!{value}.IsWellFormedOriginalString()", "Invalid URI reference.");
        if (Kind(schema) == JsonSchemaType.String && type.TrimEnd('?') == "string")
        {
            if (schema.MinLength != null) Check($"{value}.EnumerateRunes().Count() < {schema.MinLength}", "Too short.");
            if (schema.MaxLength != null) Check($"{value}.EnumerateRunes().Count() > {schema.MaxLength}", "Too long.");
            var pattern = schema.Pattern;
            if (pattern != null)
            {
                try { _ = new Regex(pattern, RegexOptions.ECMAScript | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)); }
                catch (ArgumentException) { throw new ContractError(206, "Invalid regular expression."); }
                lines.Add("try {");
                Check($"!System.Text.RegularExpressions.Regex.IsMatch({value}, {Quote(pattern)}, System.Text.RegularExpressions.RegexOptions.ECMAScript | System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250))", "Invalid format.");
                lines.Add($"}} catch (System.Text.RegularExpressions.RegexMatchTimeoutException) {{ Invalid({path}, \"Pattern timed out.\"); }}");
            }
            if (FormatEmitter.Body(schema.Format) is { } body)
            {
                var method = "ValidFormat" + value;
                functions.Add($$"""
                    static bool {{method}}(string text)
                    {
                        try
                        {
                            {{body}}
                        }
                        catch (ArgumentException) { return false; }
                        catch (global::System.Text.RegularExpressions.RegexMatchTimeoutException) { return false; }
                    }
                    """);
                Check($"!{method}({value})", $"Invalid {schema.Format}.");
            }
            if (schema.Format == "email") Check($"!System.Net.Mail.MailAddress.TryCreate({value}, out var mail{value}) || mail{value}.Address != {value}", "Invalid email.");
            if (schema.Const is { } literal) Check($"{value} != {Quote(literal)}", "Unexpected literal.");
        }
        if (Kind(schema) is JsonSchemaType.Number or JsonSchemaType.Integer)
        {
            if (schema.Enum is { Count: > 0 } && type.StartsWith("global::", StringComparison.Ordinal))
            {
                // The built-in enum converter accepts integers without a declared member.
                var exclusions = schema.Enum.Where(item => item != null && !JsonNullSentinel.IsJsonNullSentinel(item))
                    .Select(item => $"{value} != ({type.TrimEnd('?')})({item!.ToJsonString()}L)").ToArray();
                Check(exclusions.Length == 0 ? "true" : string.Join(" && ", exclusions), "Unknown enum value.");
            }
            if (floating) Check($"!double.IsFinite({value})", "Expected a finite number.");
            Bound(schema.Minimum, "<");
            Bound(schema.Maximum, ">");
            Bound(schema.ExclusiveMinimum, "<=");
            Bound(schema.ExclusiveMaximum, ">=");
            if (schema.MultipleOf is { } step)
            {
                if (floating) lines.Add("try {");
                Check($"Convert.ToDecimal({value}, CultureInfo.InvariantCulture) % {step.ToString(CultureInfo.InvariantCulture)}m != 0", "Invalid multiple.");
                if (floating) lines.Add($"}} catch (OverflowException) {{ Invalid({path}, \"Value exceeds decimal range.\"); }}");
            }
        }
        if (Kind(schema) == JsonSchemaType.Array && schema.Items != null)
        {
            if (schema.MinItems != null) Check($"{value}.Length < {schema.MinItems}", "Too few items.");
            if (schema.MaxItems != null) Check($"{value}.Length > {schema.MaxItems}", "Too many items.");
            if (schema.UniqueItems == true)
            {
                if (Kind(schema.Items) is JsonSchemaType.Object or JsonSchemaType.Array)
                    throw new ContractError(206, "uniqueItems requires scalar items.");
                Check($"{value}.Distinct().Count() != {value}.Length", "Duplicate items.");
            }
            var element = type.TrimEnd('?');
            var itemType = element.Substring(0, element.Length - 2);
            var nested = new List<string>();
            string i = "i" + index++;
            string child = $"{path} + \"[\" + {i} + \"]\"";
            if (!itemType.EndsWith("?", StringComparison.Ordinal) && (itemType is "string" or "Uri" or "byte[]" ||
                Kind(schema.Items) is JsonSchemaType.Object or JsonSchemaType.Array || schema.Items.Discriminator != null))
            {
                nested.Add($"if ({value}[{i}] is null) Invalid({child}, \"Null item.\");");
                checks++;
            }
            Validate(nested, schema.Items, $"{value}[{i}]", child, itemType, depth + " + 1");
            if (nested.Count > 0)
                lines.Add($"for (var {i} = 0; {i} < {value}.Length && errors?.Count is not >= 100; {i}++) {{ {string.Join("\n",nested)} }}");
        }
        if (type.StartsWith("Dictionary<", StringComparison.Ordinal))
        {
            if (schema.MinProperties != null) Check($"{value}.Count < {schema.MinProperties}", "Too few properties.");
            if (schema.MaxProperties != null) Check($"{value}.Count > {schema.MaxProperties}", "Too many properties.");
            var dictionary = type.TrimEnd('?');
            int start = "Dictionary<string, ".Length;
            string itemType = dictionary.Substring(start, dictionary.Length - start - 1);
            if (schema.AdditionalProperties is { } extra)
                Entries(lines, extra, value, path, itemType, depth, false);
        }
        if (schema.Discriminator is { } discriminator)
        {
            foreach (var item in (schema.OneOf ?? schema.AnyOf!).OfType<OpenApiSchemaReference>())
            {
                var target = item.RecursiveTarget!;
                var child = models.Full(Pascal(Options(target, "name")["name"]?.GetValue<string>() ?? item.Reference.Id!));
                var variable = "caseValue" + index++;
                var method = ObjectMethod(target, child, discriminator.DefaultMapping?.Reference.Id == item.Reference.Id ? null : discriminator.PropertyName);
                lines.Add($"if ({value} is {child} {variable}) {method}({variable}, {path}, {depth});");
            }
        }
        else if ((schema.OneOf is { Count: > 0 } ? schema.OneOf : schema.AnyOf) is { Count: > 0 } choices)
        {
            var cases = choices.Where(s => s.Type != JsonSchemaType.Null).ToArray();
            if (cases.Length == 1) Validate(lines, cases[0], value, path, type.TrimEnd('?'), depth);
            else for (int i = 0; i < cases.Length; i++)
            {
                var child = models.TypeOf(cases[i], type.TrimEnd('?').Split('.').Last() + "Case" + i, true);
                var variable = "caseValue" + index++;
                var nested = new List<string>();
                Validate(nested, cases[i], variable, path, child, depth);
                if (nested.Count > 0)
                    lines.Add($"if ({value} is {child} {variable}) {{ {string.Join("\n", nested)} }}");
            }
        }
        else if (schema.Properties?.Count > 0 || schema.AllOf?.Count > 0 || Kind(schema) == JsonSchemaType.Object && !type.StartsWith("Dictionary<", StringComparison.Ordinal))
        {
            var concrete = type.TrimEnd('?');
            var method = ObjectMethod(schema, concrete);
            lines.Add($"{method}({value}, {path}, {depth});");
        }
        if (lines.Count == 0) return;
        output.Add($"if ({expression} is {{ }} {value}) {{ {string.Join("\n", lines)} }}");
    }

    private void Entries(List<string> output, IOpenApiSchema schema, string dictionary, string path,
        string type, string depth, bool json)
    {
        string item = "entry" + index++;
        string variable = "element" + index++;
        string key = $"({path}.Length == 0 ? {item}.Key : {path} + \".\" + {item}.Key)";
        var nested = new List<string>();
        if (json) nested.Add($"try {{ var {variable} = {item}.Value.Deserialize<{type}>(WireJson.Info<{type}>());");
        else nested.Add($"var {variable} = {item}.Value;");
        if (!AllowsNull(schema) && (Kind(schema) is JsonSchemaType.Array or JsonSchemaType.Object ||
            type is "string" or "Uri" or "byte[]" || schema.Discriminator != null))
        {
            nested.Add($"if ({variable} is null) Invalid({key}, \"Null value.\");");
            checks++;
        }
        Validate(nested, schema, variable, key, type, depth + " + 1");
        if (json)
        {
            nested.Add($"}} catch (JsonException) {{ Invalid({key}, \"Invalid property value.\"); }}");
            checks++;
        }
        if (nested.Count > 1)
            output.Add($"foreach (var {item} in {dictionary}) {{ if (errors?.Count >= 100) break; {string.Join("\n", nested)} }}");
    }

    private string ObjectMethod(IOpenApiSchema schema, string type, string? discriminator = null)
    {
        if (methods.TryGetValue(type, out var existing)) return existing;
        string method = "Check" + methods.Count;
        methods[type] = method;
        var statements = new List<string>();
        var counts = new List<string>();
        foreach (var (wire, property, required) in RecordEmitter.Properties(schema, true))
        {
            if (wire == discriminator) { counts.Add("1"); continue; }
            string member = Pascal(wire);
            counts.Add(required ? "1" : $"(input.{member}Specified ? 1 : 0)");
            string path = $"(path.Length == 0 ? {Quote(wire)} : path + {Quote("." + wire)})";
            var memberType = models.TypeOf(property, type.Split('.').Last() + member, true);
            foreach (var part in RecordEmitter.Parts(schema))
                if (part.Properties?.TryGetValue(wire, out var rule) == true)
                    Validate(statements, rule, "input." + member, path, memberType, "depth + 1");
        }
        if (schema.AdditionalProperties is { } extra)
        {
            string valueType = models.TypeOf(extra, type.Split('.').Last() + "Value", true);
            Entries(statements, extra, "input.AdditionalData", "path", valueType, "depth", true);
        }
        if (schema.MinProperties.HasValue || schema.MaxProperties.HasValue)
        {
            counts.Add(RecordEmitter.CapturesExtra(schema) ? "input.AdditionalData.Count" : "0");
            statements.Add($"int count = {string.Join(" + ", counts)};");
            if (schema.MinProperties.HasValue) statements.Add($"if (count < {schema.MinProperties}) Invalid(path, \"Too few properties.\");");
            if (schema.MaxProperties.HasValue) statements.Add($"if (count > {schema.MaxProperties}) Invalid(path, \"Too many properties.\");");
        }
        checks++;
        functions.Add($$"""
            void {{method}}({{type}} input, string path, int depth)
            {
                if (depth > 64) { Invalid(path, "Object too deep."); return; }
                {{string.Join("\n", statements)}}
            }
            """);
        return method;
    }
}
