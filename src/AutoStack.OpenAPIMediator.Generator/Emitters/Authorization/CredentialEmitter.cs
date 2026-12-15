using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Authorization;

internal sealed class CredentialEmitter
{
    private readonly SortedDictionary<string, IOpenApiSecurityScheme> schemes = new(StringComparer.Ordinal);

    internal void Include(string id, IOpenApiSecurityScheme scheme)
    {
        if (scheme.Type is SecuritySchemeType.ApiKey or SecuritySchemeType.MutualTLS ||
            scheme.Type == SecuritySchemeType.Http && string.Equals(scheme.Scheme, "basic", StringComparison.OrdinalIgnoreCase))
            schemes[id] = scheme;
    }

    internal void Emit(DocumentPipeline run)
    {
        if (schemes.Count == 0) return;
        var methods = new List<string>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pair in schemes)
        {
            var scheme = pair.Value;
            var stem = pair.Key.Any(char.IsLetterOrDigit) ? Pascal(pair.Key) : "Scheme";
            var name = stem;
            for (int i = 2; !used.Add(name); i++) name = stem + i;
            string arguments, read, invoke;
            var challenge = "";
            if (scheme.Type == SecuritySchemeType.ApiKey)
            {
                if (string.IsNullOrWhiteSpace(scheme.Name))
                    throw new ContractError(107, $"Missing API key name in '{pair.Key}'.");
                var key = Quote(scheme.Name!);
                arguments = "string";
                invoke = "value";
                read = scheme.In switch
                {
                    ParameterLocation.Cookie => $$"""
                        if (!http.Request.Cookies.TryGetValue({{key}}, out var value) || string.IsNullOrWhiteSpace(value)) return null;
                        """,
                    ParameterLocation.Header or ParameterLocation.Query => $$"""
                        var values = http.Request.{{(scheme.In == ParameterLocation.Header ? "Headers" : "Query")}}[{{key}}];
                        if (values.Count != 1 || string.IsNullOrWhiteSpace(values[0])) return null;
                        var value = values[0]!;
                        """,
                    _ => throw new ContractError(107, $"Invalid API key location in '{pair.Key}'.")
                };
            }
            else if (scheme.Type == SecuritySchemeType.MutualTLS)
            {
                arguments = "global::System.Security.Cryptography.X509Certificates.X509Certificate2";
                read = """
                    if (!http.Request.IsHttps) return null;
                    var certificate = await http.Connection.GetClientCertificateAsync(http.RequestAborted);
                    if (certificate == null) return null;
                    """;
                invoke = "certificate";
            }
            else
            {
                arguments = "string, string";
                challenge = "options.Basic = true;";
                read = """
                    var values = http.Request.Headers.Authorization;
                    if (!http.Request.IsHttps || values.Count != 1 ||
                        !global::System.Net.Http.Headers.AuthenticationHeaderValue.TryParse(values[0], out var header) ||
                        !header.Scheme.Equals("Basic", StringComparison.OrdinalIgnoreCase) ||
                        string.IsNullOrEmpty(header.Parameter) || header.Parameter.Any(char.IsWhiteSpace)) return null;
                    string decoded;
                    try { decoded = new global::System.Text.UTF8Encoding(false, true).GetString(Convert.FromBase64String(header.Parameter)); }
                    catch (FormatException) { return null; }
                    catch (global::System.Text.DecoderFallbackException) { return null; }
                    var separator = decoded.IndexOf(':');
                    if (separator < 0 || decoded.Any(char.IsControl)) return null;
                    """;
                invoke = "decoded[..separator], decoded[(separator + 1)..]";
            }
            methods.Add($$"""
                public static AuthenticationBuilder Add{{run.Name}}{{name}}(this AuthenticationBuilder builder,
                    Func<HttpContext, {{arguments}}, global::System.Threading.CancellationToken, ValueTask<ClaimsPrincipal?>> validate)
                {
                    ArgumentNullException.ThrowIfNull(validate);
                    return builder.AddScheme<CredentialOptions, CredentialHandler>({{Quote(pair.Key)}}, options =>
                    {
                        {{challenge}}
                        options.Authenticate = async http =>
                        {
                            {{read}}
                            return await validate(http, {{invoke}}, http.RequestAborted);
                        };
                    });
                }
                """);
        }
        run.Add("", run.Name + "Credentials", $$"""
            public static class {{run.Name}}Credentials
            {
                {{string.Join("\n", methods)}}

                private sealed class CredentialOptions : AuthenticationSchemeOptions
                {
                    internal bool Basic { get; set; }
                    internal Func<HttpContext, ValueTask<ClaimsPrincipal?>> Authenticate { get; set; } = null!;
                }

                private sealed class CredentialHandler(global::Microsoft.Extensions.Options.IOptionsMonitor<CredentialOptions> options,
                    global::Microsoft.Extensions.Logging.ILoggerFactory logger, global::System.Text.Encodings.Web.UrlEncoder encoder)
                    : AuthenticationHandler<CredentialOptions>(options, logger, encoder)
                {
                    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
                    {
                        var principal = await Options.Authenticate(Context);
                        return principal?.Identities.Any(identity => identity.IsAuthenticated) == true
                            ? AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name))
                            : AuthenticateResult.NoResult();
                    }

                    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
                    {
                        if (Options.Basic && Request.IsHttps)
                            Response.Headers.Append("WWW-Authenticate", "Basic realm=\"{{run.Name}}\", charset=\"UTF-8\"");
                        return base.HandleChallengeAsync(properties);
                    }
                }
            }
            """, """
                using global::System.Security.Claims;
                using global::System.Threading.Tasks;
                using global::Microsoft.AspNetCore.Http;
                using global::Microsoft.AspNetCore.Authentication;
                using global::Microsoft.Extensions.DependencyInjection;
                """);
    }
}
