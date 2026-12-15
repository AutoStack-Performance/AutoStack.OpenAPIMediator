using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Store;
using Store.Exchange;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed class AuthenticationRegistrationTests
{
    [Fact]
    public async Task Callbacks_configure_only_the_named_handler_and_can_override_defaults()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthentication("Shop");
        Assert.Same(services, services.AddStoreAuthentication(partner: jwt => jwt.Audience = "external"));
        Assert.Same(services, services.AddExchangeAuthentication(
            shop: jwt => jwt.Audience = "store",
            bearer: jwt => jwt.MapInboundClaims = true,
            directory: jwt => jwt.TokenValidationParameters.RoleClaimType = "groups"));
        using var provider = services.BuildServiceProvider();
        var schemes = provider.GetRequiredService<IAuthenticationSchemeProvider>();
        Assert.Equal("Shop", (await schemes.GetDefaultAuthenticateSchemeAsync())?.Name);
        Assert.Equal(["Bearer", "Directory", "Partner", "Shop"],
            (await schemes.GetAllSchemesAsync()).Select(s => s.Name).Order().ToArray());
        var options = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>();
        Assert.Equal("external", options.Get("Partner").Audience);
        Assert.Equal("store", options.Get("Shop").Audience);
        Assert.False(options.Get("Shop").MapInboundClaims);
        Assert.Equal("roles", options.Get("Shop").TokenValidationParameters.RoleClaimType);
        Assert.True(options.Get("Bearer").MapInboundClaims);
        Assert.Equal("groups", options.Get("Directory").TokenValidationParameters.RoleClaimType);
    }

    [Fact]
    public void Reject_null_before_registering_any_scheme()
    {
        var services = new ServiceCollection();
        Assert.Throws<ArgumentNullException>("shop", () =>
            services.AddExchangeAuthentication(_ => { }, _ => { }, null!));
        Assert.Empty(services);
    }
}
