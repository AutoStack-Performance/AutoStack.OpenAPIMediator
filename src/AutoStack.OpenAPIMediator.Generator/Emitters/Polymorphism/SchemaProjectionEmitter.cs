using System.Text.Json.Nodes;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Polymorphism;

// Complex schemas are evaluated before projection. Multiple anyOf branches may
// match the same instance. Keep every match and retain the original wire value.
internal sealed class SchemaProjectionEmitter(DocumentPipeline run, JsonObject root)
{
    private sealed record Shape(string Type, string Reader);
    private readonly Dictionary<JsonNode, Shape> seen = [];
    private readonly HashSet<JsonNode> arrays = [];
    private readonly List<string> methods = [];
    private readonly List<string> records = [];
    private int index;
    internal string Source => string.Join("\n", methods);

    internal string Emit(string name)
    {
        var shape = Build(root, name, true);
        if (run.Wants("Models")) run.Add("Models", name, string.Join("\n", records));
        methods.Add($"internal static {shape.Type} Project(JsonElement value) => {shape.Reader}(value);");
        return shape.Type;
    }

    private Shape Build(JsonNode? schema, string name, bool wrap = false)
    {
        if (schema is JsonObject link && link["$ref"] is JsonValue reference &&
            reference.GetValue<string>() is { } pointer && pointer.StartsWith("#/$defs/", StringComparison.Ordinal))
            schema = root["$defs"]?[pointer.Substring(8).Replace("~1", "/").Replace("~0", "~")];
        if (schema is JsonObject dynamic && dynamic["$dynamicRef"] is JsonValue target &&
            root["$dynamicAnchor"] is JsonValue anchor && target.GetValue<string>().EndsWith("#" + anchor.GetValue<string>(), StringComparison.Ordinal))
            schema = root;
        if (schema != null && seen.TryGetValue(schema, out var known)) return known;
        var obj = schema as JsonObject;
        var kind = (obj?["type"] as JsonValue)?.GetValue<string>();
        var choices = (obj?["oneOf"] ?? obj?["anyOf"]) as JsonArray;
        var tuple = obj?["prefixItems"] as JsonArray;
        var fields = obj?["properties"] as JsonObject;
        if (!wrap && choices == null && tuple == null && fields == null)
        {
            if (kind == "array" && obj?["items"] is JsonObject items)
            {
                // A recursive array alias cannot expand indefinitely into a CLR array type.
                if (!arrays.Add(obj)) return Build(obj, name + "Node", true);
                var element = Build(items, name + "Item");
                arrays.Remove(obj);
                return Method(element.Type + "[]", $"value.EnumerateArray().Select({element.Reader}).ToArray()");
            }
            return kind switch
            {
                "string" => Method("string", "value.GetString()!"),
                "boolean" => Method("bool", "value.GetBoolean()"),
                "integer" => Method("long", "checked((long)value.GetDecimal())"),
                "number" => Method("double", "value.GetDouble()"),
                _ => Method("JsonElement", "value")
            };
        }

        var shape = new Shape($"global::{run.Namespace}.Models.{name}", "Read" + index++);
        if (schema != null) seen.Add(schema, shape);
        run.Claim(201, shape.Type);
        var members = new List<string> { "JsonElement Raw" };
        var args = new List<string> { "value" };
        var used = new HashSet<string> { "Raw", name };
        void Add(string member, Shape child, string test, string access, bool optional)
        {
            if (!used.Add(member)) throw new ContractError(201, $"Duplicate projection member {name}.{member}.");
            members.Add((optional ? Optional(child.Type) : child.Type) + " " + member);
            var read = $"{child.Reader}({access})";
            args.Add(optional ? $"({test}) ? {read} : default({Optional(child.Type)})" : read);
        }
        if (fields != null)
        {
            foreach (var pair in fields)
            {
                var member = Pascal(pair.Key);
                var child = Build(pair.Value, name + member);
                var key = Quote(pair.Key);
                var local = "field" + index++;
                var required = kind == "object" && obj!["required"] is JsonArray keys && keys.Any(k => k?.ToString() == pair.Key)
                    && pair.Value is JsonObject property && property["type"] is JsonValue;
                Add(member, child, $"value.ValueKind == JsonValueKind.Object && value.TryGetProperty({key}, out var {local}) && {local}.ValueKind != JsonValueKind.Null",
                    required ? $"value.GetProperty({key})" : local, !required);
            }
        }
        if (tuple != null)
        {
            for (int i = 0; i < tuple.Count; i++)
                Add("Item" + (i + 1), Build(tuple[i], name + "Item" + (i + 1)),
                    $"value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > {i} && value[{i}].ValueKind != JsonValueKind.Null", $"value[{i}]", true);
        }
        if (choices != null)
        {
            for (int i = 0; i < choices.Count; i++)
            {
                var arm = choices[i]!;
                var member = "Case" + (i + 1);
                var branch = "Branch" + index++;
                var standalone = new JsonObject { ["allOf"] = new JsonArray(arm.DeepClone()) };
                if (root["$defs"] != null) standalone["$defs"] = root["$defs"]!.DeepClone();
                methods.Add($"private static readonly global::Json.Schema.JsonSchema {branch} = global::Json.Schema.JsonSchema.FromText({Quote(standalone.ToJsonString())});");
                Add(member, Build(arm, name + member), $"Matches({branch}, value)", "value", true);
            }
        }
        if (members.Count == 1 && kind is "string" or "number" or "integer" or "boolean" or "array")
            Add("Value", Build(new JsonObject { ["type"] = kind, ["items"] = obj?["items"]?.DeepClone() }, name + "Value"), "", "value", false);
        records.Add($"public sealed partial record {name}({string.Join(", ", members)});");
        methods.Add($"private static {shape.Type} {shape.Reader}(JsonElement value) => new({string.Join(", ", args)});");
        return shape;
    }

    private Shape Method(string type, string expression)
    {
        var shape = new Shape(type, "Read" + index++);
        methods.Add($"private static {type} {shape.Reader}(JsonElement value) => {expression};");
        return shape;
    }
}
