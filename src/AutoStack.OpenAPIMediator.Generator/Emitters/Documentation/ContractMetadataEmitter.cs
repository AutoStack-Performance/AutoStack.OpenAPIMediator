namespace AutoStack.OpenAPIMediator.Generator.Emitters.Documentation;

// Compile documentation into endpoint metadata. The host never parses the source document.
internal static class ContractMetadataEmitter
{
    internal const string Types = """
        public sealed record Guide(string? Description, string? Url);
        public sealed record Contact(string? Name, string? Url, string? Email);
        public sealed record License(string? Name, string? Identifier, string? Url);
        public sealed record Tag(string? Name, string? Description, Guide? Documentation, string? Summary, string? Parent, string? Kind);
        public sealed record Variable(string Name, string? Default, string? Description, IReadOnlyList<string> Values);
        public sealed record Server(string? Url, string? Description, IReadOnlyList<Variable> Variables, string? Name);
        public sealed record DeviceFlow(string? AuthorizationUrl, string? TokenUrl, string? RefreshUrl, IReadOnlyDictionary<string, string> Scopes);
        public sealed record Scheme(string Key, string? Type, bool Deprecated, string? MetadataUrl, DeviceFlow? DeviceAuthorization);
        public sealed record Example(string Source, string MediaType, string Name, string? DataValue, string? SerializedValue);
        public sealed record Response(string Status, string? Summary, string? Description);
        public sealed record Contract(string? Title, string? Version, string? Summary, string? Description,
            string? TermsOfService, Contact? Contact, License? License, string? Dialect, Guide? Documentation,
            IReadOnlyList<Tag> Tags, IReadOnlyList<Server> Servers, IReadOnlyList<string> Webhooks,
            string? Self, IReadOnlyList<Scheme> Schemes, IReadOnlyList<string> MediaTypes);
        public sealed record Parameter(string? Name, string? Source, string? Description, bool Required, bool Deprecated,
            string? Style, bool Explode, bool AllowReserved, IReadOnlyList<string> Examples);
        public sealed record Link(string Status, string Name, string? OperationId, string? OperationRef, string? Description);
        public sealed record Requirement(string Scheme, IReadOnlyList<string> Scopes);
        public sealed record Operation(string? Id, string Method, string Path, string? PathSummary, string? PathDescription,
            Guide? Documentation, IReadOnlyList<Server> Servers, IReadOnlyList<Parameter> Parameters,
            string? BodyDescription, IReadOnlyList<string> BodyExamples, IReadOnlyList<Link> Links,
            IReadOnlyList<string> Callbacks, IReadOnlyList<IReadOnlyList<Requirement>> Security,
            IReadOnlyList<Example> Examples, IReadOnlyList<Response> Responses);
        """;

    private static string Text(object? value) => value == null ? "null" : Quote(value.ToString()!);
    private static string Flag(bool value) => value ? "true" : "false";
    private static string List(IEnumerable<string>? expressions) => "[" + string.Join(", ", expressions ?? []) + "]";
    private static string Names(IEnumerable<string>? names) =>
        List(names?.OrderBy(n => n, StringComparer.Ordinal).Select(Quote));
    private static string Guide(OpenApiExternalDocs? doc) => doc == null ? "null" :
        $"new({Text(doc.Description)}, {Text(doc.Url)})";

    private static string Servers(IEnumerable<OpenApiServer>? servers) =>
        List(servers?.Select(s =>
        {
            var variables = s.Variables?.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v =>
                $"new({Quote(v.Key)}, {Text(v.Value.Default)}, {Text(v.Value.Description)}, {List(v.Value.Enum?.Select(Quote))})");
            return $"new({Text(s.Url)}, {Text(s.Description)}, {List(variables)}, {Text(s.Name)})";
        }));

    internal static void ValidateTags(OpenApiDocument document)
    {
        if (document.Tags == null) return;
        var tags = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var tag in document.Tags)
        {
            if (tag.Name is not { Length: > 0 } name || tags.ContainsKey(name))
                throw new ContractError(1, "Tags require unique names.");
            tags.Add(name, tag.Parent?.Reference.Id);
        }
        var complete = new HashSet<string>(StringComparer.Ordinal);
        foreach (var root in tags.Keys)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (string? current = root; current != null && !complete.Contains(current); current = tags[current])
            {
                if (!tags.ContainsKey(current)) throw new ContractError(3, $"Unknown parent tag '{current}'.", current);
                if (!seen.Add(current)) throw new ContractError(1, $"Circular parent tag '{current}'.", current);
            }
            complete.UnionWith(seen);
        }
    }

    internal static string Document(OpenApiDocument document)
    {
        var info = document.Info;
        var contact = info.Contact is { } c ? $"new({Text(c.Name)}, {Text(c.Url)}, {Text(c.Email)})" : "null";
        var license = info.License is { } l ? $"new({Text(l.Name)}, {Text(l.Identifier)}, {Text(l.Url)})" : "null";
        var tags = document.Tags?.OrderBy(t => t.Name, StringComparer.Ordinal)
            .Select(t => $"new({Text(t.Name)}, {Text(t.Description)}, {Guide(t.ExternalDocs)}, {Text(t.Summary)}, {Text(t.Parent?.Reference.Id)}, {Text(t.Kind)})");
        return $"new Contract({Text(info.Title)}, {Text(info.Version)}, {Text(info.Summary)}, {Text(info.Description)}, " +
            $"{Text(info.TermsOfService)}, {contact}, {license}, {Text(document.JsonSchemaDialect)}, " +
            $"{Guide(document.ExternalDocs)}, {List(tags)}, {Servers(document.Servers)}, {Names(document.Webhooks?.Keys)}, " +
            $"{Text(document.Self)}, {Schemes(document)}, {Names(document.Components?.MediaTypes?.Keys)})";
    }

    private static string Schemes(OpenApiDocument document) =>
        List(document.Components?.SecuritySchemes?.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair =>
        {
            var value = pair.Value;
            var concrete = value as OpenApiSecurityScheme ?? (value as OpenApiSecuritySchemeReference)?.RecursiveTarget;
            string device = "null";
            if (value.Flows?.DeviceAuthorization is { } flow)
            {
                var scopes = flow.Scopes?.OrderBy(s => s.Key, StringComparer.Ordinal)
                    .Select(s => $"[{Quote(s.Key)}] = {Text(s.Value)}") ?? [];
                device = $"new({Text(flow.DeviceAuthorizationUrl)}, {Text(flow.TokenUrl)}, {Text(flow.RefreshUrl)}, " +
                    $"new Dictionary<string, string> {{ {string.Join(", ", scopes)} }})";
            }
            return $"new({Quote(pair.Key)}, {Text(value.Type)}, {Flag(value.Deprecated)}, {Text(concrete?.OAuth2MetadataUrl)}, {device})";
        }));

    private static IEnumerable<string> Examples(string source, IDictionary<string, IOpenApiMediaType>? content)
    {
        if (content == null) yield break;
        foreach (var media in content.OrderBy(p => p.Key, StringComparer.Ordinal))
        foreach (var pair in media.Value.Examples?.OrderBy(p => p.Key, StringComparer.Ordinal).AsEnumerable() ?? [])
        {
            var data = pair.Value.DataValue ?? pair.Value.Value;
            yield return $"new({Quote(source)}, {Quote(media.Key)}, {Quote(pair.Key)}, {Text(data?.ToJsonString())}, {Text(pair.Value.SerializedValue)})";
        }
    }

    internal static string Operation(OperationContext source, string registration)
    {
        var op = source.Operation;
        var path = source.PathItem;
        var servers = op.Servers?.Count > 0 ? op.Servers : path.Servers?.Count > 0 ? path.Servers : source.Document.Servers;
        var parameters = source.GetEffectiveParameters().Select(p =>
            $"new({Text(p.Name)}, {Text(p.In?.ToString().ToLowerInvariant())}, {Text(p.Description)}, {Flag(p.Required)}, " +
            $"{Flag(p.Deprecated)}, {Text(p.Content?.Count > 0 ? null : p.Style)}, {Flag(p.Explode)}, {Flag(p.AllowReserved)}, {Names(p.Examples?.Keys)})");
        var links = op.Responses?.OrderBy(r => r.Key, StringComparer.Ordinal)
            .SelectMany(r => r.Value.Links?.OrderBy(l => l.Key, StringComparer.Ordinal).Select(l =>
                $"new({Quote(r.Key)}, {Quote(l.Key)}, {Text(l.Value.OperationId)}, {Text(l.Value.OperationRef)}, {Text(l.Value.Description)})") ?? []);
        var examples = op.RequestBody?.Content?.Values.SelectMany(m => m.Examples?.Keys ?? Enumerable.Empty<string>());
        var values = Examples("request", op.RequestBody?.Content)
            .Concat(source.GetEffectiveParameters().SelectMany(p => Examples(p.Name!, p.Content)))
            .Concat(op.Responses!.OrderBy(r => r.Key, StringComparer.Ordinal).SelectMany(r => Examples(r.Key, r.Value.Content)));
        var responses = op.Responses!.OrderBy(r => r.Key, StringComparer.Ordinal)
            .Select(r => $"new({Quote(r.Key)}, {Text(r.Value.Summary)}, {Text(r.Value.Description)})");
        var security = (op.Security ?? source.Document.Security)?.Select(requirement =>
            List(requirement.OrderBy(p => p.Key.Reference.Id, StringComparer.Ordinal)
                .Select(p => $"new({Quote(p.Key.Reference.Id!)}, {Names(p.Value)})")));
        return $".WithMetadata(new {registration}.Operation({Text(op.OperationId)}, {Quote(source.Method.Method)}, " +
            $"{Quote(source.Path)}, {Text(path.Summary)}, {Text(path.Description)}, {Guide(op.ExternalDocs)}, {Servers(servers)}, " +
            $"{List(parameters)}, {Text(op.RequestBody?.Description)}, {Names(examples)}, {List(links)}, {Names(op.Callbacks?.Keys)}, {List(security)}, {List(values)}, {List(responses)}))";
    }
}
