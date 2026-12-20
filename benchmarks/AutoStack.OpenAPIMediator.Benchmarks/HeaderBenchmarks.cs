using System.Globalization;
using BenchmarkDotNet.Attributes;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Store.Catalog.Queries;
using Store.Commands;
using Store.Results;

namespace AutoStack.OpenAPIMediator.Benchmarks;

// Direct calls include binding, validation, dispatch and result execution. Loopback includes middleware.
[MemoryDiagnoser]
public class HeaderBenchmarks
{
    [Params("Request", "Response")] public string Direction { get; set; } = "";
    [Params(false, true)] public bool Loopback { get; set; }
    private WebApplication app = null!;
    private HttpClient client = null!;
    private RequestDelegate generated = null!, manual = null!;
    private string path = "";
    private bool input;

    [GlobalSetup]
    public async Task Setup()
    {
        app = StoreHost.Create(["--environment", "Development", "--urls", "http://127.0.0.1:0",
            "--Logging:LogLevel:Default", "Warning"]);
        input = Direction == "Request";
        var endpoint = MapComparison(app, input, "/manual/header");
        path = endpoint.RoutePattern.RawText! + (input ? "" : "?queued=true");
        generated = endpoint.RequestDelegate!;
        await app.StartAsync();
        manual = Find(app, "ManualHeader").RequestDelegate!;
        client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        client.DefaultRequestHeaders.Add("X-Store-Role", "writer");
        client.DefaultRequestHeaders.Add("item", "red");
        await Manual();
        await Generated();
    }

    private static RouteEndpoint Find(IEndpointRouteBuilder routes, string name) =>
        routes.DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Single(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == name);

    internal static object[] Authorization(IEndpointRouteBuilder routes, string name) =>
        Authorization(Find(routes, name));

    private static object[] Authorization(RouteEndpoint endpoint)
    {
        var metadata = endpoint.Metadata.Where(m => m is IAuthorizeData or AuthorizationPolicy or IAllowAnonymous).ToArray();
        if (metadata.Length == 0) throw new InvalidOperationException($"Missing authorization for {endpoint.DisplayName}.");
        return metadata;
    }

    internal static RouteEndpoint MapComparison(WebApplication app, bool input, string manualPath)
    {
        var endpoint = Find(app, input ? "ReadSimpleheaderCompactString" : "Submit");
        var builder = input
            ? app.MapGet(manualPath, async ([FromHeader(Name = "item")] string? item, ISender sender, CancellationToken ct) =>
                Results.Json(await sender.Send(new ReadSimpleheaderCompactStringQuery(item), ct)))
            : app.MapPost(manualPath, async ([FromQuery] bool? queued, HttpContext http, ISender sender, CancellationToken ct) =>
            {
                var values = http.Request.Query["queued"];
                if (values.Count > 1 || values.Count == 1 && string.IsNullOrEmpty(values[0])) return Results.BadRequest();
                var result = await sender.Send(new SubmitCommand(queued ?? false), ct);
                if (result is SubmitCreated created) return Results.Json(created.Body, statusCode: 201);
                if (result is not SubmitAccepted accepted) throw new InvalidOperationException();
                http.Response.Headers.RetryAfter = accepted.RetryAfter.ToString(CultureInfo.InvariantCulture);
                return Results.StatusCode(202);
            });
        builder.WithName("ManualHeader").WithMetadata(Authorization(endpoint));
        return endpoint;
    }

    [Benchmark(Baseline = true)] public Task Manual() => Loopback
        ? Send(input ? "/manual/header" : "/manual/header?queued=true") : Invoke(manual);

    [Benchmark] public Task Generated() => Loopback ? Send(path) : Invoke(generated);

    private async Task Send(string url)
    {
        using var request = new HttpRequestMessage(input ? HttpMethod.Get : HttpMethod.Post, url);
        using var response = await client.SendAsync(request);
        if (input ? (int)response.StatusCode != 200 || await response.Content.ReadAsStringAsync() != "\"red\""
            : (int)response.StatusCode != 202 || response.Headers.RetryAfter?.Delta != TimeSpan.FromSeconds(15))
            throw new InvalidOperationException($"Unexpected response for {url}.");
    }

    private async Task Invoke(RequestDelegate handler)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Method = input ? "GET" : "POST";
        if (input) http.Request.Headers["item"] = "red";
        else http.Request.QueryString = new QueryString("?queued=true");
        using var output = new MemoryStream();
        http.Response.Body = output;
        await handler(http);
        if (input ? http.Response.StatusCode != 200 || !output.GetBuffer().AsSpan(0, (int)output.Length).SequenceEqual("\"red\""u8)
            : http.Response.StatusCode != 202 || http.Response.Headers.RetryAfter != "15")
            throw new InvalidOperationException("Unexpected delegate result.");
    }

    // Alternate the order on a single live host so both routes share scheduling and warmup.
    internal static async Task RunPaired()
    {
        foreach (var direction in new[] { "Request", "Response" })
        {
            var test = new HeaderBenchmarks { Direction = direction, Loopback = true };
            await test.Setup();
            try
            {
                const int calls = 250;
                static async Task<double> Measure(Func<Task> invoke)
                {
                    var start = System.Diagnostics.Stopwatch.GetTimestamp();
                    for (int i = 0; i < calls; i++) await invoke();
                    return System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds / calls;
                }

                var ratios = new List<double>();
                for (int pair = 0; pair < 24; pair++)
                {
                    bool manualFirst = pair % 2 == 0;
                    double first = await Measure(manualFirst ? test.Manual : test.Generated);
                    double second = await Measure(manualFirst ? test.Generated : test.Manual);
                    if (pair < 4) continue;
                    double manualUs = manualFirst ? first : second;
                    double generatedUs = manualFirst ? second : first;
                    ratios.Add(generatedUs / manualUs);
                    Console.WriteLine(FormattableString.Invariant($"{direction} pair {pair - 3}: manual {manualUs:F2} us, generated {generatedUs:F2} us"));
                }
                ratios.Sort();
                Console.WriteLine(FormattableString.Invariant($"{direction} median generated/manual {(ratios[ratios.Count / 2 - 1] + ratios[ratios.Count / 2]) / 2:F3}"));
            }
            finally { await test.Cleanup(); }
        }
    }

    [GlobalCleanup]
    public async Task Cleanup()
    {
        client?.Dispose();
        await app.DisposeAsync();
    }
}
