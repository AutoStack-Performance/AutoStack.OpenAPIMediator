using AutoStack.OpenAPIMediator.Generator.Emitters.Models;
using AutoStack.OpenAPIMediator.Generator.Emitters.Parameters;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Xml;

// Emit one local codec per reachable object. The application records remain wire-independent.
internal sealed class XmlEmitter(bool input)
{
    private readonly Dictionary<IOpenApiSchema, string> methods = [];
    private readonly List<string> functions = [];
    private int index;

    internal static bool Accepts(string media) => media is "application/xml" or "text/xml" ||
        media.EndsWith("+xml", StringComparison.OrdinalIgnoreCase);

    private static string Name(IOpenApiSchema schema, string wire)
    {
        var local = schema.Xml?.Name ?? wire;
        try
        {
            System.Xml.XmlConvert.VerifyNCName(local);
            if (schema.Xml?.Prefix is { } prefix) System.Xml.XmlConvert.VerifyNCName(prefix);
        }
        catch (System.Xml.XmlException) { throw new ContractError(210, $"Invalid XML name on {wire}."); }
        return Quote(schema.Xml?.Namespace is { } ns ? "{" + ns + "}" + local : local);
    }

    private static string Prefix(IOpenApiSchema schema, string parent) =>
        schema.Xml is { Prefix: { } prefix, Namespace: { } ns }
            ? $"{parent}.SetAttributeValue(XNamespace.Xmlns + {Quote(prefix)}, {Quote(ns.ToString())});" : "";

    internal string Read(IOpenApiSchema schema)
    {
        var method = Object(schema);
        var name = Name(schema, (schema as OpenApiSchemaReference)?.Reference.Id ?? "root");
        return $$"""
            {{string.Join("\n", functions)}}
            using var xmlReader = global::System.Xml.XmlReader.Create(http.Request.Body,
                new global::System.Xml.XmlReaderSettings { Async = true, DtdProcessing = global::System.Xml.DtdProcessing.Prohibit,
                    XmlResolver = null, MaxCharactersInDocument = 4194304 });
            var xmlDoc = await XDocument.LoadAsync(xmlReader, LoadOptions.PreserveWhitespace, ct);
            if (xmlDoc.Root == null || xmlDoc.Root.Name != XName.Get({{name}})) throw new JsonException();
            var decoded = {{method}}(xmlDoc.Root, 0);
            """;
    }

    internal string Write(IOpenApiSchema schema, string body, string media, string status)
    {
        var method = Object(schema);
        var name = Name(schema, (schema as OpenApiSchemaReference)?.Reference.Id ?? "root");
        return $$"""
            {{string.Join("\n", functions)}}
            var xmlResult = {{method}}(WireJson.Element({{body}}), XName.Get({{name}}), 0);
            return global::Microsoft.AspNetCore.Http.Results.Text(xmlResult.ToString(SaveOptions.DisableFormatting),
                {{Quote(media)}}, statusCode: {{status}});
            """;
    }

    private string Object(IOpenApiSchema schema)
    {
        if (schema is OpenApiSchemaReference reference) schema = reference.RecursiveTarget!;
        if (methods.TryGetValue(schema, out var existing)) return existing;
        string method = (input ? "ReadXml" : "WriteXml") + methods.Count;
        methods.Add(schema, method);
        var lines = new List<string> { "if (depth > 64) throw new JsonException();" };
        lines.Add(input ? "var obj = new JsonObject();" : "var node = new XElement(name);");
        if (!input) lines.Add(Prefix(schema, "node"));
        var names = new HashSet<string>();
        foreach (var (wire, prop, _) in RecordEmitter.Properties(schema, input))
        {
            var id = index++;
            var array = Kind(prop) == JsonSchemaType.Array;
            var mode = prop.Xml?.NodeType?.ToString() ?? (array ? "None" : "Element");
            string key = Quote(wire);
            string name = Name(prop, wire);
            string item = "child" + id;
            string value = "value" + id;
            var identity = mode is "Text" or "Cdata" ? mode : array && mode == "None" && prop.Items != null
                ? "Element" + Name(prop.Items, wire) : mode + name;
            if (!names.Add(identity)) throw new ContractError(210, $"Conflicting XML node {wire}.");
            if (mode is "Attribute" or "Text" or "Cdata" && (array || Kind(prop) == JsonSchemaType.Object))
                throw new ContractError(210, $"XML {mode} requires a scalar value for {wire}.");
            string ReadValue(IOpenApiSchema field, string element) => Kind(field) == JsonSchemaType.Object
                ? $"{Object(field)}({element}, depth + 1)" : FormValueEmitter.Node(field, element + ".Value");
            string WriteValue(IOpenApiSchema field, string childName, string source) => Kind(field) == JsonSchemaType.Object
                ? $"{Object(field)}({source}, XName.Get({childName}), depth + 1)"
                : $"new XElement(XName.Get({childName}), {source}.ValueKind == JsonValueKind.String ? {source}.GetString() : {source}.GetRawText())";

            if (!input) lines.Add($"if (obj.TryGetProperty({key}, out var {value}) && {value}.ValueKind != JsonValueKind.Null) {{");
            if (array && prop.Items is { } element)
            {
                var childName = Name(element, wire);
                bool wrap = mode == "Element";
                string container = wrap ? "wrapper" + id : "node";
                if (input)
                {
                    if (wrap) lines.Add($"if (node.Elements(XName.Get({name})).SingleOrDefault() is {{ }} {container}) {{ {container}.Remove();");
                    lines.Add($"var items{id} = {container}.Elements(XName.Get({childName})).ToArray();");
                    if (Kind(element) != JsonSchemaType.Object)
                        lines.Add($"if (items{id}.Any(e => e.HasElements || e.Attributes().Any(a => !a.IsNamespaceDeclaration))) throw new JsonException();");
                    lines.Add($"if (items{id}.Length > 0 || {wrap.ToString().ToLowerInvariant()}) obj[{key}] = new JsonArray(items{id}.Select({item} => {ReadValue(element, item)}).ToArray());");
                    lines.Add($"foreach (var entry in items{id}) entry.Remove();");
                    if (wrap) lines.Add($"if ({container}.HasElements || {container}.Attributes().Any(a => !a.IsNamespaceDeclaration) || !string.IsNullOrWhiteSpace({container}.Value)) throw new JsonException(); }}");
                }
                else
                {
                    if (wrap) lines.Add($"var {container} = new XElement(XName.Get({name})); node.Add({container});");
                    lines.Add($"foreach (var {item} in {value}.EnumerateArray()) {container}.Add({WriteValue(element, childName, item)});");
                }
            }
            else if (mode is "Text" or "Cdata")
            {
                if (input)
                {
                    var filter = mode == "Text" ? "n is XText and not XCData" : "n is XCData";
                    lines.Add($"var nodes{id} = node.Nodes().Where(n => {filter}).Cast<XText>().ToArray();");
                    lines.Add($"if (nodes{id}.Length > 0) obj[{key}] = {FormValueEmitter.Node(prop, $"string.Concat(nodes{id}.Select(n => n.Value))")};");
                    lines.Add($"foreach (var entry in nodes{id}) entry.Remove();");
                }
                else lines.Add($"node.Add(new {(mode == "Text" ? "XText" : "XCData")}({value}.ToString()));");
            }
            else if (mode == "Attribute")
            {
                if (input) lines.Add($"if (node.Attribute(XName.Get({name})) is {{ }} {item}) {{ obj[{key}] = {ReadValue(prop, item)}; {item}.Remove(); }}");
                else lines.Add($"node.SetAttributeValue(XName.Get({name}), {value}.ValueKind == JsonValueKind.String ? {value}.GetString() : {value}.GetRawText());");
            }
            else
            {
                if (input)
                {
                    lines.Add($"if (node.Elements(XName.Get({name})).SingleOrDefault() is {{ }} {item}) {{");
                    if (Kind(prop) != JsonSchemaType.Object) lines.Add($"if ({item}.HasElements || {item}.Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new JsonException();");
                    lines.Add($"obj[{key}] = {ReadValue(prop, item)}; {item}.Remove(); }}");
                }
                else lines.Add($"node.Add({WriteValue(prop, name, value)});");
            }
            if (!input) lines.Add("}");
        }
        if (input && !schema.AdditionalPropertiesAllowed)
            lines.Add("if (node.HasElements || node.Attributes().Any(a => !a.IsNamespaceDeclaration) || !string.IsNullOrWhiteSpace(node.Value)) throw new JsonException();");
        lines.Add(input ? "return obj;" : "return node;");
        string signature = input ? $"JsonObject {method}(XElement node, int depth)" : $"XElement {method}(JsonElement obj, XName name, int depth)";
        functions.Add(signature + " {\n" + string.Join("\n", lines) + "\n}");
        return method;
    }
}
