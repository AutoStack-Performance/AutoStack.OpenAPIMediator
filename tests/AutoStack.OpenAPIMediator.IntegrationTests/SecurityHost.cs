using Microsoft.AspNetCore.DataProtection;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.Hosting;
using Store.Application;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed class SecurityHost : IAsyncLifetime
{
    private readonly X509Certificate2 server = Certificate("server", true);
    private readonly X509Certificate2 registered = Certificate("registered", false);
    private readonly X509Certificate2 other = Certificate("other", false);
    private readonly Dictionary<string, HttpClient> clients = [];
    private WebApplication app = null!;
    private NativeStore? native;
    internal void ObserveResponse(HttpResponseMessage response) => native?.ObserveResponse(response);
    internal string Credential { get; } = "sample:" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    internal int Dispatches => native?.Dispatches ?? app.Services.GetRequiredService<Orders>().Dispatches;

    private static X509Certificate2 Certificate(string name, bool isServer)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new Oid(isServer ? "1.3.6.1.5.5.7.3.1" : "1.3.6.1.5.5.7.3.2") }, true));
        if (isServer)
        {
            var names = new SubjectAlternativeNameBuilder();
            names.AddIpAddress(IPAddress.Loopback);
            request.CertificateExtensions.Add(names.Build());
        }
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow.AddHours(1));
        // Windows Schannel needs a provider-backed key for the TLS handshake.
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), null, isServer ? X509KeyStorageFlags.Exportable : X509KeyStorageFlags.DefaultKeySet);
    }

    public async Task InitializeAsync()
    {
        if (NativeStore.Enabled)
        {
            native = new NativeStore(false, server, registered.GetCertHashString(HashAlgorithmName.SHA256),
                other.GetCertHashString(HashAlgorithmName.SHA256), Credential);
            await native.StartAsync();
        }
        else await StartManaged();
        clients.Add("http", Client("http", null));
        clients.Add("https", Client("https", null));
        clients.Add("registered", Client("https", registered));
        clients.Add("other", Client("https", other));
    }

    private async Task StartManaged()
    {
        app = StoreHost.Create(["--environment", "Development", "--Logging:LogLevel:Default", "Warning"],
            ConfigureSecurity, builder =>
            {
                builder.Configuration["Legacy:Credential"] = Credential;
                builder.Configuration["Certificate:ClientSha256"] = registered.GetCertHashString(HashAlgorithmName.SHA256);
                builder.WebHost.ConfigureKestrel(options =>
                {
                    options.Listen(IPAddress.Loopback, 0);
                    options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(https =>
                    {
                        https.ServerCertificate = server;
                        https.ClientCertificateMode = ClientCertificateMode.AllowCertificate;
                        // Both client pins are trusted at transport level. Only one has a Store account.
                        https.ClientCertificateValidation = (cert, _, _) => cert.Equals(registered) || cert.Equals(other);
                    }));
                });
            });
        await app.StartAsync();
    }

    private HttpClient Client(string scheme, X509Certificate2? certificate)
    {
        var handler = new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false };
        handler.ServerCertificateCustomValidationCallback = (_, cert, _, errors) =>
            server.Equals(cert) && (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == 0;
        if (certificate != null) handler.ClientCertificates.Add(certificate);
        return new HttpClient(handler) { BaseAddress = native != null ? (scheme == "http" ? native.Http : native.Https) : new Uri(app.Urls.Single(url => url.StartsWith(scheme + "://", StringComparison.Ordinal))) };
    }

    internal HttpClient GetClient(string? profile) => clients[profile ?? "https"];

    public async Task DisposeAsync()
    {
        foreach (var client in clients.Values) client.Dispose();
        if (native != null) await native.DisposeAsync();
        else await app.DisposeAsync();
        server.Dispose();
        registered.Dispose();
        other.Dispose();
    }

    private static readonly SymmetricSecurityKey SigningKey = new(RandomNumberGenerator.GetBytes(32));

    internal static string SigningKeyBase64 => Convert.ToBase64String(SigningKey.Key);

    internal static void ConfigureSecurity(IServiceCollection services)
    {
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        foreach (var scheme in new[] { "Shop", "Directory", "Bearer", "Partner" })
        {
            services.Configure<JwtBearerOptions>(scheme, options =>
            {
                options.Authority = null;
                options.Audience = "store-api";
                options.TokenValidationParameters.ValidIssuer = scheme;
                options.TokenValidationParameters.IssuerSigningKey = SigningKey;
                options.TokenValidationParameters.ClockSkew = TimeSpan.Zero;
            });
        }
        services.AddSingleton<IStartupFilter, ObservePrincipal>();
    }

    private sealed class ObservePrincipal : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (http, invoke) =>
            {
                http.Response.OnStarting(() =>
                {
                    http.Response.Headers["X-Test-Subject"] = http.User.FindFirst("sub")?.Value ?? "none";
                    return Task.CompletedTask;
                });
                await invoke();
            });
            next(app);
        };
    }

    internal static string Token(string variant)
    {
        if (variant == "malformed") return "not.a.jwt";
        var claims = new Dictionary<string, object> { ["sub"] = "example" };
        switch (variant)
        {
            case "tab": claims["scope"] = "inventory\texport"; break;
            case "duplicate": claims["scope"] = "inventory inventory"; break;
            case "wrong-claim": claims["Scope"] = "inventory"; break;
            case "role-only": claims["roles"] = "writer"; break;
            case "partner": claims["scope"] = "orders manage"; break;
            case "partner-read": claims["scope"] = "orders"; break;
            case "manager": claims["roles"] = "manager"; claims["scope"] = "inventory"; break;
            case "multiple-roles": claims["roles"] = new[] { "reader", "manager" }; claims["scope"] = "inventory"; break;
            case "wrong-case": claims["roles"] = "Writer"; claims["scope"] = "inventory"; break;
            case "partial-role": claims["roles"] = "writer.plus"; claims["scope"] = "inventory"; break;
            case "writer": claims["roles"] = "writer"; claims["scope"] = "inventory"; break;
            case "scp": claims["scp"] = "export inventory"; break;
            case "mapped": claims["http://schemas.microsoft.com/identity/claims/scope"] = "inventory"; break;
            case "repeated": claims["scope"] = new[] { "inventory", "export" }; break;
            case "split": claims["scope"] = "inventory"; claims["scp"] = "export"; break;
            case "directory-writer": claims["roles"] = "writer"; claims["scope"] = "profile"; break;
            case "directory-no-profile": claims["roles"] = "writer"; break;
            case "directory": claims["scope"] = "profile"; break;
            case "wrong-branch": claims["scope"] = "inventory"; break;
            case "empty": break;
            case "not-yet" or "expired" or "bad-key" or "bad-issuer" or "bad-audience": claims["scope"] = "inventory"; break;
            default: claims["scope"] = variant; break;
        }
        return Sign(claims, variant);
    }

    internal static string Sign(Dictionary<string, object> claims, string variant = "", string? issuer = null)
    {
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer ?? variant switch { "directory" or "directory-writer" or "directory-no-profile" or "wrong-branch" => "Directory", "bearer" => "Bearer", "partner" or "partner-read" => "Partner", "bad-issuer" => "Other", _ => "Shop" },
            Audience = variant == "bad-audience" ? "other-api" : "store-api",
            Claims = claims,
            NotBefore = DateTime.UtcNow.AddMinutes(variant == "not-yet" ? 7 : -15),
            Expires = DateTime.UtcNow.AddMinutes(variant == "expired" ? -10 : 15),
            SigningCredentials = new SigningCredentials(variant == "bad-key"
                ? new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)) : SigningKey, SecurityAlgorithms.HmacSha256)
        });
    }

}
