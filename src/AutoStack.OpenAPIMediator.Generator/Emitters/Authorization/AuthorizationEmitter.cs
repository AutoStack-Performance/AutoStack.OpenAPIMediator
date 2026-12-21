using System.Text.Json.Nodes;
using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Authorization;

internal static class AuthorizationEmitter
{
    private sealed record Selector(string? Policy, bool Anonymous, string[]? Roles = null);
    private sealed record Requirement(string Scheme, bool OAuth, string[] Values);

    internal static string Resolve(OperationContext source, JsonObject options, DocumentPipeline run)
    {
        var root = Options(source.Document, "authorization", "routePrefix");
        var inherited = Select(root, source.Document.Security?.Count, Roles(source.Document));
        var local = Select(options, source.Operation.Security?.Count, Roles(source.Operation));
        var security = source.Operation.Security ?? source.Document.Security;
        if (source.Operation.Security?.Count == 0) return ".AllowAnonymous()";
        var selector = local ?? inherited;
        if (local is { Anonymous: false, Roles: null } && inherited?.Roles is { } parentRoles)
            selector = local with { Roles = parentRoles };
        if (security is not { Count: > 0 })
        {
            if (selector?.Anonymous == true || selector == null && security != null) return ".AllowAnonymous()";
            if (selector == null) throw new ContractError(107, $"Configure authorization for {source.Operation.OperationId}.");
            if (selector.Roles is { Length: > 0 } required)
            {
                if (run.Wants("Endpoints")) run.IncludeSchemePolicy();
                return (selector.Policy == null ? ".RequireAuthorization()" : $".RequireAuthorization({Quote(selector.Policy)})")
                    + $".WithMetadata(new global::AutoStack.OpenAPIMediator.Generated.SecurityMetadata([], false, [{Arguments(required)}], {(selector.Policy == null ? "null" : Quote(selector.Policy))}))"
                    + $".RequireAuthorization(policy => global::AutoStack.OpenAPIMediator.Generated.SchemePolicy.RequireRoles(" +
                    $"policy, typeof(global::{run.Namespace}.{run.Name}EndpointRegistration), group.ServiceProvider, [{Arguments(required)}]))";
            }
            return selector.Policy == null ? ".RequireAuthorization()" : $".RequireAuthorization({Quote(selector.Policy)})";
        }

        var optional = security.Any(group => group.Count == 0);
        if (optional && source.Operation.Security == null && local?.Roles != null)
            throw new ContractError(108, "Supply non-optional security when restricting access with x-roles.", "x-roles");
        if (optional && (local != null || source.Operation.Security == null && inherited != null) ||
            !optional && source.Operation.Security == null && selector?.Anonymous == true)
            throw new ContractError(108, "Authorization contradicts the security requirements.");
        if (optional || source.Operation.Security != null && inherited?.Anonymous == true) selector = local;

        var branches = security.Where(group => group.Count != 0).Select(group =>
            group.OrderBy(pair => pair.Key.Reference.Id, StringComparer.Ordinal).Select(pair =>
            {
                var id = pair.Key.Reference.Id;
                if (string.IsNullOrWhiteSpace(id) || source.Document.Components?.SecuritySchemes?.TryGetValue(id!, out var scheme) != true ||
                    scheme.Type == null)
                    throw new ContractError(107, $"Declare the security scheme '{id}' in components.securitySchemes.");
                if (run.Wants("Endpoints")) run.Authentication.Include(id!, scheme);
                var oauth = scheme.Type is SecuritySchemeType.OAuth2 or SecuritySchemeType.OpenIdConnect;
                var values = pair.Value?.Distinct(StringComparer.Ordinal).OrderBy(v => v, StringComparer.Ordinal).ToArray()
                    ?? throw new ContractError(108, $"Specify an array of requirements for '{id}'.");
                if (values.Any(value => string.IsNullOrWhiteSpace(value) || oauth && value.Any(char.IsWhiteSpace)))
                    throw new ContractError(108, $"Specify separate nonempty scopes or roles for '{id}'.");
                // A replacement stays bound to the scheme that required the native roles.
                if (!oauth && values.Length > 0 && selector?.Roles is { } replacement)
                    values = replacement;
                return new Requirement(id!, oauth, values);
            }).ToArray()).ToArray();
        if (branches.Length == 0) return ".AllowAnonymous()";

        if (run.Wants("Endpoints")) run.IncludeSchemePolicy();
        var schemes = branches.SelectMany(b => b.Select(r => r.Scheme)).Distinct(StringComparer.Ordinal);
        var policy = $"policy.AddAuthenticationSchemes({Arguments(schemes)})";
        var document = $"typeof(global::{run.Namespace}.{run.Name}EndpointRegistration), group.ServiceProvider";
        var metadata = branches.Select(group => "[" + string.Join(", ", group.Select(r =>
            $"new({Quote(r.Scheme)}, {Flag(r.OAuth)}, [{Arguments(r.Values)}])")) + "]");
        var start = $".WithMetadata(new global::AutoStack.OpenAPIMediator.Generated.SecurityMetadata([{string.Join(", ", metadata)}], {Flag(optional)}, [{Arguments(selector?.Roles ?? [])}], {(selector?.Policy == null ? "null" : Quote(selector.Policy))}))"
            + ".RequireAuthorization(policy => global::AutoStack.OpenAPIMediator.Generated.SchemePolicy.";
        if (!optional) policy += ".RequireAuthenticatedUser()";
        if (!optional && branches.Length == 1 && branches[0].Length == 1 && branches[0][0] is { OAuth: true } single && selector == null)
        {
            return start + $"RequireScope({policy}, {document}, [{Arguments(single.Values)}]))";
        }

        string Emit(Requirement requirement) =>
            $"new({Quote(requirement.Scheme)}, {(requirement.OAuth ? "true" : "false")}, [{Arguments(requirement.Values)}])";
        var groups = branches.Select(group => "[" + string.Join(", ", group.Select(Emit)) + "]");
        var extra = selector?.Policy != null ? Quote(selector.Policy) : "null";
        return start + $"RequireOpenApiSecurity({policy}, {document}, [{string.Join(", ", groups)}], {Flag(optional)}, {Flag(selector != null)}, {extra}, [{Arguments(selector?.Roles ?? [])}]))";
    }

    private static string Flag(bool value) => value ? "true" : "false";
    private static string Arguments(IEnumerable<string> values) => string.Join(", ", values.Select(Quote));

    private static string[]? Roles(IOpenApiExtensible source)
    {
        if (source.Extensions?.TryGetValue("x-roles", out var value) != true) return null;
        if (value is not JsonNodeExtension { Node: JsonArray items })
            throw new ContractError(108, "x-roles must be an array of role names.", "x-roles");

        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (item is not JsonValue json || JsonNullSentinel.IsJsonNullSentinel(json) || !json.TryGetValue<string>(out var name) ||
                string.IsNullOrWhiteSpace(name) || name.Trim() != name || name.Any(char.IsControl))
                throw new ContractError(108, "Use nonempty role names without surrounding whitespace or control characters.", "x-roles");
            names.Add(name);
        }
        return names.ToArray();
    }

    private static Selector? Select(JsonObject options, int? security, string[]? roles)
    {
        if (roles != null && security == 0)
            throw new ContractError(108, "x-roles requires authentication and cannot accompany security: [].", "x-roles");
        if (!options.TryGetPropertyValue("authorization", out var node))
            return roles == null ? null : new Selector(null, false, roles);
        if (node is not JsonObject auth || auth.Count != 1)
            throw new ContractError(108, "Supply exactly one authorization selector.");
        var selector = auth.Single();
        var result = selector.Key switch
        {
            "policy" when selector.Value is JsonValue policy && policy.TryGetValue<string>(out var name) && !string.IsNullOrWhiteSpace(name)
                => new Selector(name, false),
            "authenticated" when selector.Value is JsonValue authFlag && authFlag.TryGetValue<bool>(out var enabled) && enabled => new Selector(null, false),
            "anonymous" when selector.Value is JsonValue anonymous && anonymous.TryGetValue<bool>(out var allow) && allow => new Selector(null, true),
            _ => throw new ContractError(108, "Invalid authorization selector.")
        };
        if (security.HasValue && (security.Value == 0) != result.Anonymous)
            throw new ContractError(108, "Authorization contradicts the security declaration.");
        if (roles != null && (result.Anonymous || result.Policy != null))
            throw new ContractError(108, "Use x-roles without an anonymous or named policy selector.", "x-roles");
        return result with { Roles = roles };
    }
}
