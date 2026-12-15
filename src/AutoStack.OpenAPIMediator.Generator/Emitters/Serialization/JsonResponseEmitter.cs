namespace AutoStack.OpenAPIMediator.Generator.Emitters.Serialization;

internal static class JsonResponseEmitter
{
    public static IEnumerable<string> Write(string type, string body, string media, string status)
    {
        // ASP.NET Core can otherwise turn a JSON null into an empty response.
        if (type.EndsWith("?", StringComparison.Ordinal))
            yield return $"if ({body} is null) return global::Microsoft.AspNetCore.Http.Results.Text(\"null\", {Quote(media)}, statusCode: {status});";
        yield return $"return global::Microsoft.AspNetCore.Http.Results.Json<{type}>({body}, WireJson.Info<{type}>(), contentType: {Quote(media)}, statusCode: {status});";
    }
}
