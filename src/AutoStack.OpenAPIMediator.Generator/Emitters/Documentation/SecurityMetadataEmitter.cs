using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Documentation;

// The registered endpoint owns effective requirements. Only scheme definitions come from components.
internal static class SecurityMetadataEmitter
{
    internal static string Emit(DocumentPipeline run, OpenApiDocument document)
    {
        if (!run.HasSchemePolicy) return "";
        var schemes = new List<string>();
        foreach (var pair in document.Components?.SecuritySchemes?.OrderBy(p => p.Key, StringComparer.Ordinal).AsEnumerable() ?? [])
        {
            run.Cancellation.ThrowIfCancellationRequested();
            if (pair.Value.Type != null)
                schemes.Add($"{Quote(pair.Key)} => {Scheme(pair.Value)},");
        }
        return $$"""
            private static void DescribeAccess(OpenApiOperation operation, OpenApiDocument document,
                global::AutoStack.OpenAPIMediator.Generated.SecurityMetadata security)
            {
                operation.Security = [];
                foreach (var alternative in security.Alternatives)
                {
                    var requirement = new OpenApiSecurityRequirement();
                    foreach (var item in alternative)
                    {
                        document.Components ??= new OpenApiComponents();
                        var schemes = document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                        if (!schemes.ContainsKey(item.Scheme))
                        {
                            schemes.Add(item.Scheme, item.Scheme switch
                            {
                                {{string.Join("\n", schemes)}}
                                _ => throw new global::System.InvalidOperationException("Unknown security scheme " + item.Scheme)
                            });
                        }
                        requirement.Add(new OpenApiSecuritySchemeReference(item.Scheme, document), [.. item.Values]);
                    }
                    operation.Security.Add(requirement);
                }
                if (security.Optional) operation.Security.Add(new OpenApiSecurityRequirement());
                if (security.Roles.Length > 0)
                {
                    operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                    var roles = new global::System.Text.Json.Nodes.JsonArray();
                    foreach (var role in security.Roles) roles.Add(global::System.Text.Json.Nodes.JsonValue.Create(role));
                    operation.Extensions["x-roles"] = new JsonNodeExtension(roles);
                }
            }
            """;
    }

    private static string Scheme(IOpenApiSecurityScheme scheme)
    {
        var values = new List<string> { $"Type = SecuritySchemeType.{scheme.Type}" };
        if (scheme.Description is { } description) values.Add("Description = " + Quote(description));
        if (scheme.Name is { } name) values.Add("Name = " + Quote(name));
        if (scheme.In is { } location) values.Add($"In = ParameterLocation.{location}");
        if (scheme.Scheme is { } http) values.Add("Scheme = " + Quote(http));
        if (scheme.BearerFormat is { } format) values.Add("BearerFormat = " + Quote(format));
        if (scheme.Deprecated) values.Add("Deprecated = true");
        AddUri(values, "OpenIdConnectUrl", scheme.OpenIdConnectUrl);
        var concrete = scheme as OpenApiSecurityScheme ?? (scheme as OpenApiSecuritySchemeReference)?.RecursiveTarget;
        AddUri(values, "OAuth2MetadataUrl", concrete?.OAuth2MetadataUrl);
        if (scheme.Flows is { } flows)
        {
            var items = new List<string>();
            AddFlow(items, "Implicit", flows.Implicit);
            AddFlow(items, "Password", flows.Password);
            AddFlow(items, "ClientCredentials", flows.ClientCredentials);
            AddFlow(items, "AuthorizationCode", flows.AuthorizationCode);
            AddFlow(items, "DeviceAuthorization", flows.DeviceAuthorization);
            values.Add($"Flows = new OpenApiOAuthFlows {{ {string.Join(", ", items)} }}");
        }
        return $"new OpenApiSecurityScheme {{ {string.Join(", ", values)} }}";
    }

    private static void AddUri(List<string> values, string name, Uri? uri)
    {
        if (uri != null)
            values.Add($"{name} = new global::System.Uri({Quote(uri.OriginalString)}, global::System.UriKind.RelativeOrAbsolute)");
    }

    private static void AddFlow(List<string> items, string name, OpenApiOAuthFlow? flow)
    {
        if (flow == null) return;
        var values = new List<string>();
        AddUri(values, "AuthorizationUrl", flow.AuthorizationUrl);
        AddUri(values, "TokenUrl", flow.TokenUrl);
        AddUri(values, "RefreshUrl", flow.RefreshUrl);
        AddUri(values, "DeviceAuthorizationUrl", flow.DeviceAuthorizationUrl);
        var scopes = flow.Scopes?.OrderBy(s => s.Key, StringComparer.Ordinal)
            .Select(s => $"[{Quote(s.Key)}] = {Quote(s.Value ?? string.Empty)}") ?? [];
        values.Add($"Scopes = new Dictionary<string, string> {{ {string.Join(", ", scopes)} }}");
        items.Add($"{name} = new OpenApiOAuthFlow {{ {string.Join(", ", values)} }}");
    }
}
