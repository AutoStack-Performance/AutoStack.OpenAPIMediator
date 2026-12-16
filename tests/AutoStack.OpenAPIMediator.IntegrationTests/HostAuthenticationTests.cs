using System.Security.Claims;
using AutoStack.OpenAPIMediator.Generated;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Store.Exchange;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed class HostAuthenticationTests
{
    [Theory]
    [InlineData("read write", "writer manager", "user", true)]
    [InlineData("write read", "manager writer", null, true)]
    [InlineData("read write", "writer", "user", false)]
    [InlineData("read write", "writer Manager", "user", false)]
    [InlineData("read", "writer manager", "user", false)]
    [InlineData(null, "writer manager", null, false)]
    [InlineData(null, "writer manager", "app", false)]
    [InlineData("read write", "writer manager", "app", false)]
    [InlineData("read write", "writer manager", "unknown", false)]
    [InlineData("read write", "writer manager", "user user", false)]
    public async Task Host_keeps_enriched_principal_and_requires_one_complete_identity(
        string? scopes, string roles, string? kind, bool expected)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddExchangeAuthorization(options =>
        {
            options.RoleMatch = RoleMatch.All;
            options.UseHostAuthentication = true;
            options.StrictIdentityClaims = true;
        });
        await using var provider = services.BuildServiceProvider();
        var policy = new AuthorizationPolicyBuilder("Shop").RequireAuthenticatedUser()
            .RequireOpenApiSecurity(typeof(ExchangeEndpointRegistration), provider,
                [[new("Shop", true, ["read", "write"])]], false, true, null, ["writer", "manager"]).Build();
        Assert.Empty(policy.AuthenticationSchemes);
        var user = new ClaimsIdentity("host");
        user.AddClaim(new("trusted", "server"));
        foreach (var role in roles.Split(' ')) user.AddClaim(new(ClaimTypes.Role, role));
        if (scopes != null) user.AddClaim(new("scp", scopes));
        foreach (var value in kind?.Split(' ') ?? []) user.AddClaim(new("idtyp", value));
        var secondary = new ClaimsIdentity("other");
        secondary.AddClaim(new(ClaimTypes.Role, "manager"));
        secondary.AddClaim(new("scp", "write"));
        var principal = new ClaimsPrincipal([user, secondary]);
        var http = new DefaultHttpContext { RequestServices = provider, User = principal };
        var auth = provider.GetRequiredService<IAuthorizationService>();
        var result = await auth.AuthorizeAsync(principal, http, policy);
        Assert.Equal(expected, result.Succeeded);
        Assert.Same(principal, http.User);
        Assert.True(http.User.HasClaim("trusted", "server"));
    }
}
