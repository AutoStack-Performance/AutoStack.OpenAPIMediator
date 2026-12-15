using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Microsoft.AspNetCore.Http;

namespace AutoStack.OpenAPIMediator.Benchmarks;

// Isolate the two checks in the 202 response path from routing, serialization and scheduling.
[MemoryDiagnoser, GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory), CategoriesColumn]
public class HeaderGuardBenchmarks
{
    private readonly HttpContext http = new DefaultHttpContext();
    private readonly string header = "15";

    [GlobalSetup]
    public void Setup()
    {
        http.Request.QueryString = new QueryString("?queued=true");
        if (RepeatedLookup() || SingleLookup() || EnumerableCheck() || SpanCheck())
            throw new InvalidOperationException("Expected valid input.");
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Query")]
    public bool RepeatedLookup() => http.Request.Query["queued"].Count > 1 ||
        http.Request.Query["queued"].Count == 1 && string.IsNullOrEmpty(http.Request.Query["queued"][0]);

    [Benchmark, BenchmarkCategory("Query")]
    public bool SingleLookup() => http.Request.Query["queued"] is { Count: > 1 } or [null or ""];

    [Benchmark(Baseline = true), BenchmarkCategory("Retry-After")]
    public bool EnumerableCheck() => string.IsNullOrWhiteSpace(header) || header.Any(c => char.IsControl(c) || c > 126);

    [Benchmark, BenchmarkCategory("Retry-After")]
    public bool SpanCheck() => string.IsNullOrWhiteSpace(header) || header.AsSpan().ContainsAnyExceptInRange(' ', '~');
}
