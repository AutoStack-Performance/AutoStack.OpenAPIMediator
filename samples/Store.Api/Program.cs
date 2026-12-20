using Store.Sales;
using System.Security.Cryptography;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using System.Text.Encodings.Web;
using Mediator;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Store;
using Store.Application;
using Store.Exchange;
using Store.Catalog;
using Store.Warehouse;
using Store.Queries;

var app = StoreHost.Create(args);
app.Run();

public static class StoreHost
{
    public static WebApplication Create(string[] args, Action<IServiceCollection>? configure = null, Action<WebApplicationBuilder>? configureHost = null)
    {
        CatalogVocabulary.Register();
        var builder = WebApplication.CreateBuilder(args);
        configureHost?.Invoke(builder);
        if (builder.Environment.IsDevelopment() && builder.Configuration["Certificate:ClientSha256"] != null)
            builder.WebHost.ConfigureKestrel(server => server.ConfigureHttpsDefaults(https =>
            {
                https.ClientCertificateMode = ClientCertificateMode.AllowCertificate;
                // A development client can be trusted by TLS without owning a Store account.
                if (builder.Configuration["Certificate:AdditionalTransportPin"] is { Length: > 0 } extra)
                    https.ClientCertificateValidation = (cert, _, _) =>
                    {
                        var pin = cert.GetCertHashString(HashAlgorithmName.SHA256);
                        return pin == builder.Configuration["Certificate:ClientSha256"] || pin == extra;
                    };
            }));
        builder.Services.AddStoreJson().AddExchangeJson().AddWarehouseJson().AddCatalogJson();
        builder.Services.AddSingleton<Orders>();
        builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
        builder.Services.AddMediator(options =>
        {
            options.Assemblies = [typeof(GetOrderQuery)];
        });
        ValueTask<ClaimsPrincipal?> Principal(string scheme, string role, bool valid) =>
            ValueTask.FromResult<ClaimsPrincipal?>(builder.Environment.IsDevelopment() && valid
                ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], scheme)) : null);
        ValueTask<ClaimsPrincipal?> Role(string scheme, string value) => Principal(scheme, value, value is "reader" or "writer");

        builder.Services.AddAuthentication("StoreDemo")
            .AddScheme<AuthenticationSchemeOptions, DemoAuthentication>("StoreDemo", _ => { })
            .AddStoreStoreRole((_, value, _) => Role("StoreRole", value))
            .AddExchangeRole((_, value, _) => Role("Role", value))
            .AddExchangeClientKey((_, value, _) => Role("ClientKey", value))
            .AddExchangeSession((_, value, _) => Role("Session", value))
            .AddExchangeLegacy((_, user, password, _) =>
            {
                var expected = builder.Configuration["Legacy:Credential"];
                return Principal("Legacy", "basic", !string.IsNullOrEmpty(expected) &&
                    CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(expected)),
                        SHA256.HashData(Encoding.UTF8.GetBytes(user + ":" + password))));
            })
            .AddExchangeCertificate((_, client, _) => Principal("Certificate", "certificate",
                string.Equals(client.GetCertHashString(HashAlgorithmName.SHA256),
                    builder.Configuration["Certificate:ClientSha256"], StringComparison.OrdinalIgnoreCase)))
            .AddPolicyScheme("ShopAlias", null, options => options.ForwardDefault = "Shop");
        builder.Services.AddStoreAuthentication(
            partner: options =>
            {
                options.Authority = builder.Configuration["Partner:Authority"];
                options.Audience = builder.Configuration["Partner:Audience"];
            });
        builder.Services.AddExchangeAuthentication(
            bearer: options =>
            {
                options.Authority = builder.Configuration["Bearer:Authority"];
                options.Audience = builder.Configuration["Bearer:Audience"];
            },
            directory: options =>
            {
                options.Authority = builder.Configuration["Directory:Authority"];
                options.Audience = builder.Configuration["Directory:Audience"];
            },
            shop: options =>
            {
                options.Authority = builder.Configuration["Shop:Authority"];
                options.Audience = builder.Configuration["Shop:Audience"];
            });
        builder.Services.AddExchangeAuthorization(options =>
        {
            options.AllowApplicationTokens = builder.Configuration.GetValue<bool>("Exchange:AllowApplicationTokens");
            options.IdentityTypeClaim = builder.Configuration["Exchange:IdentityTypeClaim"] ?? options.IdentityTypeClaim;
            options.ApplicationIdentityType = builder.Configuration["Exchange:ApplicationIdentityType"] ?? options.ApplicationIdentityType;
            options.UserIdentityType = builder.Configuration["Exchange:UserIdentityType"] ?? options.UserIdentityType;
        });
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy("Shop.Write", policy => policy.AddAuthenticationSchemes("Shop").RequireRole("writer"));

        configure?.Invoke(builder.Services);
        var app = builder.Build();
        if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Store:Diagnostics"))
        {
            var orders = app.Services.GetRequiredService<Orders>();
            app.Use(async (context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers["X-Store-DynamicCode"] = global::System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported.ToString();
                    context.Response.Headers["X-Store-Dispatches"] = orders.Dispatches.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    context.Response.Headers["X-Store-Subject"] = Uri.EscapeDataString(context.User.FindFirst("sub")?.Value ?? "none");
                    return Task.CompletedTask;
                });
                await next(context);
            });
        }
        app.UseAuthentication();
        app.UseAuthorization();
        app.Use(Store.Warehouse.Endpoints.BatchCorrelation.Invoke);
        app.Use(async (context, next) =>
        {
            try { await next(context); }
            catch (KeyNotFoundException) { context.Response.StatusCode = 404; }
            catch (StaleOrderException) { context.Response.StatusCode = 412; }
        });
#if !STORE_EXPORT
        if (app.Environment.IsDevelopment())
        {
            app.MapStoreOpenApi();
            app.MapCatalogOpenApi();
            app.MapExchangeOpenApi();
            app.MapWarehouseOpenApi();
            app.MapStoreReference();
        }
#endif
        app.MapStoreEndpoints();
        app.MapWarehouseEndpoints();
        app.MapExchangeEndpoints();
        app.MapCatalogEndpoints();
        return app;
    }
}

// Development-only demonstration scheme. Production hosts configure a real identity provider.
internal sealed class DemoAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, IWebHostEnvironment environment)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var role = Request.Headers["X-Store-Role"].ToString();
        if (!environment.IsDevelopment() || role is not ("reader" or "writer"))
            return Task.FromResult(AuthenticateResult.NoResult());
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}
