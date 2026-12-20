using Store.Sales;
using System.Net.Http.Json;
using System.Text;
using BenchmarkDotNet.Attributes;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Store.Commands;
using Store.Models;
using Store.Queries;

namespace AutoStack.OpenAPIMediator.Benchmarks;

// Compare loopback calls for fixed inputs. Both groups use the same application, policies and handlers.
[MemoryDiagnoser]
public class HttpBenchmarks
{
    private WebApplication app = null!;
    private HttpClient client = null!;
    private string path = "";
    private string? body;
    private int status;

    [Params("GET", "Route", "POST", "Validated", "Polymorphic", "Header")]
    public string Scenario { get; set; } = "";

    [GlobalSetup]
    public async Task Setup()
    {
        app = StoreHost.Create(["--environment", "Development", "--urls", "http://127.0.0.1:0",
            "--Logging:LogLevel:Default", "Warning"]);
        // Reading the data source finalizes endpoint conventions. Collect the
        // generated policies before adding any of the comparison routes.
        var summary = HeaderBenchmarks.Authorization(app, "GetSummary");
        var orderPolicy = HeaderBenchmarks.Authorization(app, "GetOrder");
        var search = HeaderBenchmarks.Authorization(app, "Orders_search");
        var payment = HeaderBenchmarks.Authorization(app, "SubmitPayment");
        var group = app.MapGroup("/manual");
        group.MapGet("/summary", async (ISender sender, CancellationToken ct) =>
            Results.Json(await sender.Send(new GetSummaryQuery(), ct)))
            .WithMetadata(summary);
        group.MapGet("/orders/{orderId}", async (Guid orderId, ISender sender, CancellationToken ct) =>
            Results.Json(await sender.Send(new GetOrderQuery(orderId), ct)))
            .WithMetadata(orderPolicy);
        group.MapPost("/orders/search", async (SearchOrdersRequest? input, ISender sender, CancellationToken ct) =>
        {
            if (input?.Term is { } term && (term is long count && count < 0 || term is string { Length: 0 }))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["term"] = ["Invalid term."] });
            return Results.Json(await sender.Send(new SearchOrdersQuery(input), ct));
        }).WithMetadata(search);
        group.MapPost("/payments", async (Payment input, ISender sender, CancellationToken ct) =>
        {
            if (input is CardPayment card && card.Token.EnumerateRunes().Count() < 2)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["token"] = ["Too short."] });
            return Results.Json<Payment>(await sender.Send(new SubmitPaymentCommand(input), ct));
        }).WithMetadata(payment);
        HeaderBenchmarks.MapComparison(app, input: false, "/manual/submissions");
        await app.StartAsync();
        client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        client.DefaultRequestHeaders.Add("X-Store-Role", "writer");
        using var response = await client.PostAsJsonAsync("/api/v1/orders", new { reference = "abc", quantity = 1 });
        response.EnsureSuccessStatusCode();
        var order = (await response.Content.ReadFromJsonAsync<Order>())!;
        (path, body, status) = Scenario switch
        {
            "GET" => ("/summary", null, 200),
            "Route" => ($"/orders/{order.Id:D}", null, 200),
            "POST" => ("/submissions?queued=false", "", 201),
            "Validated" => ("/orders/search", """{"term":"abc"}""", 200),
            "Polymorphic" => ("/payments", """{"kind":"card","token":"abc"}""", 200),
            "Header" => ("/submissions?queued=true", "", 202),
            _ => throw new InvalidOperationException()
        };
        await Manual();
        await Generated();
    }

    [Benchmark(Baseline = true)] public Task Manual() => Send("/manual");
    [Benchmark] public Task Generated() => Send("/api/v1");

    private async Task Send(string prefix)
    {
        using var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, prefix + path);
        if (!string.IsNullOrEmpty(body)) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request);
        if ((int)response.StatusCode != status ||
            status == 202 && response.Headers.RetryAfter?.Delta != TimeSpan.FromSeconds(15))
            throw new InvalidOperationException($"Unexpected {response.StatusCode} for {prefix}{path}.");
    }

    [GlobalCleanup]
    public async Task Cleanup()
    {
        client.Dispose();
        await app.DisposeAsync();
    }
}
