using Microsoft.AspNetCore.DataProtection;
using Store.Sales;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Store.Application;
using Store.Models;
using Store.Queries;
using Xunit;

namespace AutoStack.OpenAPIMediator.IntegrationTests;

public sealed partial class StoreTests : IAsyncLifetime
{
    private readonly WebApplication app = StoreHost.Create(["--environment", "Development",
        "--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default", "Warning"],
        services => services.AddDataProtection().UseEphemeralDataProtectionProvider());
    private readonly HttpClient client = new();
    private readonly NativeStore? native = NativeStore.Enabled ? new() : null;
    private int Dispatches => native?.Dispatches ?? Orders.Dispatches;
    private Orders Orders => app.Services.GetRequiredService<Orders>();

    public async Task InitializeAsync()
    {
        await app.StartAsync();
        if (native != null) await native.StartAsync();
        client.BaseAddress = new Uri((native?.Http.ToString().TrimEnd('/') ?? app.Urls.Single()) + "/api/v1/");
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        if (native != null) await native.DisposeAsync();
        await app.DisposeAsync();
    }

    private async Task<HttpResponseMessage> Send(string method, string path, int status, string? json = null,
        string? role = "writer", string? version = null, int dispatched = 1, string media = "application/json",
        string? weights = null, string? state = null, string? tags = null, string? correlation = null)
    {
        var before = Dispatches;
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (role != null) request.Headers.Add("X-Store-Role", role);
        if (version != null) request.Headers.Add("If-Match", version);
        if (tags != null) request.Headers.Add("X-Tags", tags);
        if (weights != null) request.Headers.Add("X-Weights", weights);
        if (state != null) request.Headers.Add("X-State", state);
        if (correlation != null) request.Headers.Add("x-correlation-id", correlation);
        if (json != null) request.Content = new StringContent(json, Encoding.UTF8, media);
        var response = await client.SendAsync(request);
        Assert.True((int)response.StatusCode == status,
            $"{method} {path} expected {status}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        native?.ObserveResponse(response);
        Assert.Equal(before + dispatched, Dispatches);
        return response;
    }

    private const string Valid = """{"reference":"abc","quantity":4,"tags":["blue","small"]}""";

    [Fact]
    public async Task Anonymous_authenticated_policy_and_opt_out()
    {
        var health = await Send("GET", "health-information", 200, role: null);
        Assert.Equal("ok", await health.Content.ReadFromJsonAsync<string>());
        await Send("GET", "orders", 401, role: null, dispatched: 0);
        await Send("POST", "orders", 403, Valid, "reader", dispatched: 0);
        await Send("GET", "orders", 200, role: "reader");
        var file = await Send("GET", "exports/example", 200);
        Assert.Equal("application/octet-stream", file.Content.Headers.ContentType?.MediaType);
        Assert.Equal("example", await file.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Uuid_constraints_reject_bad_paths_before_dispatch()
    {
        await Send("PATCH", "orders/not-a-uuid/status", 404, dispatched: 0);
    }

    [Fact]
    public async Task Lifecycle_handles_headers_partial_query_presence_and_preconditions()
    {
        var created = await Send("POST", "orders", 201, Valid);
        var order = (await created.Content.ReadFromJsonAsync<Order>())!;
        var uri = ((ILiveQuery)new GetOrderQuery(order.Id)).QueryUri;
        Assert.Equal(uri, created.Headers.Location);
        var path = uri.ToString();
        var tag = created.Headers.ETag!.ToString();
        var single = await Send("GET", path, 200);
        Assert.Equal(uri, single.Content.Headers.ContentLocation);
        Assert.Equal("abc", (await single.Content.ReadFromJsonAsync<Order>())!.Reference);
        var patch = path + "/status";
        const string progress = """{"status":"in-progress","note":"ready"}""";
        await Send("PATCH", patch, 400, progress, dispatched: 0);
        var changed = await Send("PATCH", patch, 200, progress, version: tag);
        Assert.Equal("changed", changed.Headers.GetValues("X-Note").Single());
        Assert.NotEqual(tag, changed.Headers.ETag!.ToString());
        await Send("PATCH", patch, 412, progress, version: tag);
        var preserved = await Send("PATCH", patch, 200, """{"status":"completed"}""",
            version: changed.Headers.ETag.ToString());
        Assert.False(preserved.Headers.Contains("X-Note"));
        Assert.Equal("ready", (await preserved.Content.ReadFromJsonAsync<Order>())!.Note);
        var cleared = await Send("PATCH", patch, 200, """{"status":"completed","note":null}""",
            version: preserved.Headers.ETag!.ToString());
        Assert.Null((await cleared.Content.ReadFromJsonAsync<Order>())!.Note);
        await Send("PATCH", patch, 400, """{"status":"invalid"}""", version: tag, dispatched: 0);
        await Send("PATCH", patch, 400, """{"status":0}""", version: tag, dispatched: 0);
        await Send("PUT", path, 200, Valid);
        var deleted = await Send("DELETE", path, 204);
        Assert.Empty(await deleted.Content.ReadAsByteArrayAsync());
        await Send("GET", path, 404);
    }

    [Fact]
    public async Task Query_defaults_filtering_pagination_and_union_search()
    {
        for (int i = 0; i < 11; i++)
            await Send("POST", "orders", 201, Valid.Replace("abc", "ref-" + i));
        var summary = await Send("GET", "summary", 200);
        Assert.Equal(11, await summary.Content.ReadFromJsonAsync<int>());
        async Task<int> Count(string method, string path, string? body = null)
        {
            var response = await Send(method, path, 200, body);
            return (await response.Content.ReadFromJsonAsync<Order[]>())!.Length;
        }
        Assert.Equal(10, await Count("GET", "orders"));
        Assert.Equal(2, await Count("GET", "orders?limit=2&tags=blue&tags=small&status=pending"));
        Assert.Equal(1, await Count("GET", "orders?cursor=10"));
        Assert.Equal(0, await Count("GET", "orders?status=in-progress"));
        Assert.Equal(11, await Count("POST", "orders/search"));
        Assert.Equal(11, await Count("POST", "orders/search", """{"term":4}"""));
        Assert.Equal(1, await Count("POST", "orders/search", """{"term":"4"}"""));
        await Send("POST", "orders/search", 400, """{"term":true}""", dispatched: 0);
    }

    [Fact]
    public async Task Status_cases_and_json_discriminators()
    {
        var immediate = await Send("POST", "submissions", 201);
        Assert.NotEqual(Guid.Empty, (await immediate.Content.ReadFromJsonAsync<Receipt>())!.Id);
        await Send("POST", "submissions?queued=", 400, dispatched: 0);
        await Send("POST", "submissions?queued=true&queued=false", 400, dispatched: 0);
        var deferred = await Send("POST", "submissions?queued=true", 202);
        Assert.Equal(TimeSpan.FromSeconds(15), deferred.Headers.RetryAfter!.Delta);
        Assert.Empty(await deferred.Content.ReadAsByteArrayAsync());
        foreach (var body in new[] { """{"token":"abc","kind":"card"}""", """{"kind":"bank","reference":"ref"}""" })
        {
            var response = await Send("POST", "payments", 200, body);
            var data = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(2, data.EnumerateObject().Count());
            Assert.Equal(JsonDocument.Parse(body).RootElement.GetProperty("kind").GetString(), data.GetProperty("kind").GetString());
        }
    }
}
