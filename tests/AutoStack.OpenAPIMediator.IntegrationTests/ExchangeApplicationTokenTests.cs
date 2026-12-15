using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi.YamlReader;
using SharpYaml.Serialization;
using Store.Application;
using Store.Exchange;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed class ApplicationTokenHost : IAsyncLifetime
{
    private readonly WebApplication app = StoreHost.Create(["--environment", "Development",
        "--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning",
        "--Exchange:AllowApplicationTokens", "true"], SecurityHost.ConfigureSecurity);
    internal HttpClient Client { get; } = new();
    private readonly NativeStore? native = NativeStore.Enabled ? new(applications: true) : null;
    internal void ObserveResponse(HttpResponseMessage response) => native?.ObserveResponse(response);
    internal int Dispatches => native?.Dispatches ?? app.Services.GetRequiredService<Orders>().Dispatches;

    public async Task InitializeAsync()
    {
        if (native != null) await native.StartAsync();
        else await app.StartAsync();
        Client.BaseAddress = native?.Http ?? new Uri(app.Urls.Single());
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        if (native != null) await native.DisposeAsync();
        await app.DisposeAsync();
    }
}

public sealed class ExchangeApplicationTokenTests(ApplicationTokenHost host) : IClassFixture<ApplicationTokenHost>
{
    public static IEnumerable<object[]> Cases()
    {
        var yaml = new YamlStream();
        using var input = File.OpenText(Path.Combine(AppContext.BaseDirectory, "store32.openapi.yaml"));
        yaml.Load(input);
        var document = YamlConverter.ToJsonNode(yaml.Documents.Single())!;
        foreach (var row in document["x-application-token-cases"]!.AsArray())
            yield return [row!.ToJsonString()];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Exchange_application_tokens(string json)
    {
        var row = JsonNode.Parse(json)!;
        var claims = row["claims"]!.AsObject().ToDictionary(p => p.Key, p => p.Value is JsonArray array
            ? (object)array.Select(v => v!.GetValue<string>()).ToArray() : p.Value!.GetValue<string>());
        await Check("/api/exchange/access/" + row["path"], row["status"]!.GetValue<int>(),
            SecurityHost.Sign(claims, issuer: row["issuer"]?.GetValue<string>() ?? "Shop"), row["role"]?.GetValue<string>());
    }

    [Fact]
    public async Task Shared_authentication_does_not_enable_application_tokens_for_other_documents()
    {
        var token = SecurityHost.Sign(new() { ["idtyp"] = "app", ["roles"] = "writer" });
        await Check("/api/warehouse/access/warehouse", 403, token);
        await Check("/api/exchange/access/write", 204, token);
    }

    private async Task Check(string path, int status, string token, string? role = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (role != null) request.Headers.Add("X-Store-Role", role);
        int before = host.Dispatches;
        using var response = await host.Client.SendAsync(request);
        host.ObserveResponse(response);
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(before + (status == 204 ? 1 : 0), host.Dispatches);
    }

    [Fact]
    public void Reject_ambiguous_identity_configuration()
    {
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddExchangeAuthorization(options =>
        {
            options.AllowApplicationTokens = true;
            options.ApplicationIdentityType = "user";
        }));
    }

    [Fact]
    public async Task Custom_claim_and_identity_types()
    {
        await using var native = NativeStore.Enabled ? new NativeStore(applications: true, customIdentity: true) : null;
        await using var app = native == null ? StoreHost.Create(["--environment", "Development", "--urls", "http://127.0.0.1:0",
            "--Logging:LogLevel:Default", "Warning", "--Exchange:AllowApplicationTokens", "true",
            "--Exchange:IdentityTypeClaim", "actor", "--Exchange:ApplicationIdentityType", "service",
            "--Exchange:UserIdentityType", "human"], SecurityHost.ConfigureSecurity) : null;
        if (native != null) await native.StartAsync();
        else await app!.StartAsync();
        using var client = new HttpClient { BaseAddress = native?.Http ?? new Uri(app!.Urls.Single()) };
        foreach (var (kind, status) in new[] { ("service", 204), ("app", 403), ("human", 403) })
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                SecurityHost.Sign(new() { ["actor"] = kind, ["roles"] = "writer" }));
            using var response = await client.GetAsync("/api/exchange/access/write");
            native?.ObserveResponse(response);
            Assert.Equal(status, (int)response.StatusCode);
        }
    }
}
