using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Authorization;

// The host opts into generated registrations and supplies all credential validation.
internal sealed class AuthenticationEmitter
{
    private readonly CredentialEmitter credentials = new();
    private readonly SortedSet<string> schemes = new(StringComparer.Ordinal);

    internal void Include(string id, IOpenApiSecurityScheme scheme)
    {
        if (scheme is OpenApiSecuritySchemeReference || Options(scheme, "generate")["generate"]?.GetValue<bool>() == false) return;
        credentials.Include(id, scheme);
        if (scheme.Type is not (SecuritySchemeType.OAuth2 or SecuritySchemeType.OpenIdConnect) &&
            !(scheme.Type == SecuritySchemeType.Http &&
              string.Equals(scheme.Scheme, "bearer", StringComparison.OrdinalIgnoreCase) &&
              (string.IsNullOrEmpty(scheme.BearerFormat) ||
               string.Equals(scheme.BearerFormat, "JWT", StringComparison.OrdinalIgnoreCase)))) return;
        schemes.Add(id);
    }

    internal void Emit(DocumentPipeline run)
    {
        credentials.Emit(run);
        if (schemes.Count == 0) return;
        var used = new HashSet<string>(StringComparer.Ordinal) { "services", "builder", "options" };
        var parameters = new List<string>();
        var checks = new List<string>();
        var registrations = new List<string>();
        foreach (var scheme in schemes)
        {
            var name = scheme.Any(char.IsLetterOrDigit) ? Pascal(scheme) : "Scheme";
            var stem = char.ToLowerInvariant(name[0]) + name.Substring(1);
            var parameter = stem;
            for (int i = 2; !used.Add(parameter); i++) parameter = stem + i;
            if (SyntaxFacts.GetKeywordKind(parameter) != SyntaxKind.None) parameter = "@" + parameter;
            parameters.Add($"global::System.Action<global::Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerOptions> {parameter}");
            checks.Add($"global::System.ArgumentNullException.ThrowIfNull({parameter});");
            registrations.Add($$"""
                builder.AddJwtBearer({{Quote(scheme)}}, options =>
                {
                    options.MapInboundClaims = false;
                    options.TokenValidationParameters.RoleClaimType = "roles";
                    {{parameter}}(options);
                });
                """);
        }
        run.Add("", run.Name + "Authentication", $$"""
            public static class {{run.Name}}AuthenticationRegistration
            {
                public static IServiceCollection Add{{run.Name}}Authentication(
                    this IServiceCollection services, {{string.Join(", ", parameters)}})
                {
                    {{string.Join("\n", checks)}}
                    var builder = services.AddAuthentication();
                    {{string.Join("\n", registrations)}}
                    services.AddAuthorization();
                    return services;
                }
            }
            """, "using global::Microsoft.Extensions.DependencyInjection;", requiresJwt: true);
    }
}
