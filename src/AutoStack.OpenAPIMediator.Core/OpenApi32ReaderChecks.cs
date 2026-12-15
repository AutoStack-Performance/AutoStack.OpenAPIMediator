using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;
using Microsoft.OpenApi.YamlReader;
using SharpYaml.Serialization;

namespace AutoStack.OpenAPIMediator.Core;

// Microsoft.OpenApi 3.10 still requires response descriptions and merges custom
// methods into PathItem.Operations, losing evidence of reserved method names.
internal static class OpenApi32ReaderChecks
{
    internal static void Check(string text, string format, OpenApiDiagnostic diagnostic, CancellationToken ct)
    {
        foreach (var error in diagnostic.Errors.Where(e =>
            e.Message == "The field 'description' in 'response' object is REQUIRED.").ToArray())
            diagnostic.Errors.Remove(error);

        if (text.IndexOf("additionalOperations", StringComparison.Ordinal) < 0) return;
        JsonNode? root;
        if (format == "yaml")
        {
            using var input = new StringReader(text);
            var yaml = new YamlStream();
            yaml.Load(input);
            root = YamlConverter.ToJsonNode(yaml.Documents.Single());
        }
        else root = JsonNode.Parse(text);
        if (root is not JsonObject document) return;

        void CheckPaths(JsonNode? paths)
        {
            if (paths is not JsonObject map) return;
            foreach (var path in map)
            {
                ct.ThrowIfCancellationRequested();
                if (path.Value is not JsonObject item || item["additionalOperations"] is not JsonObject methods) continue;
                foreach (var method in methods)
                {
                    if (method.Key is "GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD" or "OPTIONS" or "TRACE" or "QUERY")
                        diagnostic.Errors.Add(new OpenApiError(path.Key, $"Declare {method.Key} directly on the path item."));
                }
            }
        }
        CheckPaths(document["paths"]);
        CheckPaths(document["webhooks"]);
        CheckPaths(document["components"]?["pathItems"]);
    }
}
