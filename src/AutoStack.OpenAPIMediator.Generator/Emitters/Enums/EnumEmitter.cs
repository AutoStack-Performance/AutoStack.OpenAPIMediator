using System.Text.Json;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Enums;

internal static class EnumEmitter
{
    internal static string Emit(string name, IOpenApiSchema schema)
    {
        bool numeric = Kind(schema) == JsonSchemaType.Integer;
        var members = new List<string>();
        var read = new List<string>();
        var write = new List<string>();
        var names = new HashSet<string>();
        foreach (var item in schema.Enum!)
        {
            if (item == null && AllowsNull(schema)) continue;
            if (item == null || item.GetValueKind() != (numeric ? JsonValueKind.Number : JsonValueKind.String))
                throw new ContractError(200, $"Enum {name} must have homogeneous literals.");
            string wire = numeric ? item.ToJsonString() : item.GetValue<string>();
            if (numeric && !long.TryParse(wire, out _)) throw new ContractError(200, $"Invalid integer literal in {name}.");
            string member = numeric ? "Value" + wire.Replace("-", "Minus") : Pascal(wire);
            if (!names.Add(member) || member == name) throw new ContractError(205, $"Ambiguous member {name}.{member}.");
            string literal = numeric ? wire + "L" : Quote(wire);
            members.Add(numeric ? $"{member} = {literal}" : $"[JsonStringEnumMemberName({literal})] {member}");
            read.Add($"{literal} => {name}.{member},");
            write.Add($"{name}.{member} => {literal},");
        }
        return $$"""
            {{Doc(schema.Description)}}[JsonConverter(typeof({{name}}Converter))]
            public enum {{name}}{{(numeric ? " : long" : "")}} { {{string.Join(",\n", members)}} }
            public sealed class {{name}}Converter : JsonConverter<{{name}}>
            {
                public override {{name}} Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
                {
                    if (reader.TokenType != JsonTokenType.{{(numeric ? "Number" : "String")}}) throw new JsonException();
                    return reader.{{(numeric ? "GetInt64" : "GetString")}}() switch
                    {
                        {{string.Join("\n", read)}}
                        _ => throw new JsonException("Unknown {{name}}.")
                    };
                }
                public override void Write(Utf8JsonWriter writer, {{name}} value, JsonSerializerOptions options)
                    => writer.{{(numeric ? "WriteNumberValue" : "WriteStringValue")}}(value switch
                    {
                        {{string.Join("\n", write)}}
                        _ => throw new JsonException("Unknown {{name}}.")
                    });
            }
            """;
    }
}
