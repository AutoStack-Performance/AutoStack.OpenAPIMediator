using System.Text.Json;
using System.Text.Json.Serialization;
using Json.Schema;

internal static class CatalogVocabulary
{
    public const string Id = "https://example.org/store/vocab/inventory";
    private static readonly Lazy<bool> Registration = new(() =>
    {
        SchemaKeywordRegistry.Register<PackSizeKeyword>(KeywordJson.Default);
        VocabularyRegistry.Register(new Vocabulary(Id, typeof(PackSizeKeyword)));
        return true;
    });

    internal static void Register() => _ = Registration.Value;
}

[SchemaKeyword("packSize")]
[SchemaSpecVersion(SpecVersion.Draft202012)]
[Vocabulary(CatalogVocabulary.Id)]
[JsonConverter(typeof(PackSizeConverter))]
internal sealed record PackSizeKeyword(int Size) : IJsonSchemaKeyword
{
    public KeywordConstraint GetConstraint(SchemaConstraint constraint,
        ReadOnlySpan<KeywordConstraint> siblings, EvaluationContext context) =>
        new("packSize", (evaluation, _) =>
        {
            if (evaluation.LocalInstance is System.Text.Json.Nodes.JsonValue value &&
                value.TryGetValue<int>(out var count) && count % Size == 0) return;
            evaluation.Results.Fail("packSize", "Expected a whole number of packs.");
        });
}

internal sealed class PackSizeConverter : Json.More.WeaklyTypedJsonConverter<PackSizeKeyword>
{
    public override PackSizeKeyword Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        reader.GetInt32() is > 0 and var size ? new(size) : throw new JsonException("Invalid pack size.");

    public override void Write(Utf8JsonWriter writer, PackSizeKeyword value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value.Size);
}

[JsonSerializable(typeof(PackSizeKeyword))]
internal partial class KeywordJson : JsonSerializerContext;
