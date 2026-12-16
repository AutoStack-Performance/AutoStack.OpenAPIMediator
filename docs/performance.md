# Local performance baseline

The December 15, 2026 measurements below are a short Windows 11 x64 run on an AMD Ryzen 7 7840U with .NET SDK 11.0.101, .NET 11.0.1 and BenchmarkDotNet 0.15.8. The external toolchain could not identify this .NET 11 runtime, so these measurements use the in-process toolchain. There is one warmup and three short measured iterations. The wide error intervals make these useful fixtures for future runs. Avoid treating a small ratio difference as a regression.

```sh
dotnet run -c Release --no-restore --project benchmarks/AutoStack.OpenAPIMediator.Benchmarks -- --filter '*' --job short --inProcess --warmupCount 1 --iterationCount 3 --iterationTime 150 --launchCount 1 --artifacts artifacts/qualitybench
```

## Generator

The fixture starts with a generated YAML contract. Generate includes parsing, emission, formatting and Roslyn source delivery. Cached repeats the identical compilation. EditOperation renames one operation. The fixture checks file counts and fails if the changed or new source count differs from three. Timings exclude package restore and application compilation.

| Operations | Files | UTF-8 bytes | Changed or added after rename |
| ---: | ---: | ---: | ---: |
| 10 | 22 | 32,142 | 3 |
| 100 | 202 | 283,602 | 3 |
| 500 | 1,002 | 1,404,802 | 3 |
| 1,000 | 2,002 | 2,806,302 | 3 |

| Method | Operations | Mean | Error | StdDev | Gen0 | Gen1 | Gen2 | Allocated |
| -------------- | ----------- | ---------------: | --------------: | -------------: | -----------: | -----------: | ----------: | -------------: |
| Parse | 10 | 1,916.1 μs | 607.23 μs | 33.28 μs | 31.2500 | - | - | 293.31 KB |
| Generate | 10 | 107,201.8 μs | 109,677.33 μs | 6,011.78 μs | - | - | - | 4521.11 KB |
| Cached | 10 | 104.0 μs | 65.42 μs | 3.59 μs | 0.8929 | - | - | 10.87 KB |
| EditOperation | 10 | 24,205.4 μs | 22,017.62 μs | 1,206.86 μs | - | - | - | 1734.83 KB |
| Parse | 100 | 3,248.3 μs | 1,653.58 μs | 90.64 μs | 312.5000 | 208.3333 | - | 2602.24 KB |
| Generate | 100 | 158,871.9 μs | 245,249.33 μs | 13,442.94 μs | 4000.0000 | 1000.0000 | - | 41031.28 KB |
| Cached | 100 | 181.3 μs | 84.04 μs | 4.61 μs | 8.0645 | - | - | 67.96 KB |
| EditOperation | 100 | 26,268.2 μs | 27,688.29 μs | 1,517.69 μs | 1250.0000 | 500.0000 | - | 11522.27 KB |
| Parse | 500 | 20,782.9 μs | 9,944.71 μs | 545.10 μs | 1428.5714 | 1142.8571 | - | 12915.81 KB |
| Generate | 500 | 809,333.8 μs | 226,428.78 μs | 12,411.33 μs | 25000.0000 | 8000.0000 | 1000.0000 | 203314.29 KB |
| Cached | 500 | 2,048.0 μs | 170.90 μs | 9.37 μs | 25.0000 | - | - | 283.42 KB |
| EditOperation | 500 | 112,220.0 μs | 60,746.94 μs | 3,329.74 μs | 6000.0000 | 2000.0000 | - | 55237.5 KB |
| Parse | 1000 | 53,131.6 μs | 38,802.00 μs | 2,126.87 μs | 3000.0000 | 1750.0000 | - | 25834.72 KB |
| Generate | 1000 | 1,613,064.4 μs | 397,927.35 μs | 21,811.74 μs | 50000.0000 | 15000.0000 | 1000.0000 | 406588.98 KB |
| Cached | 1000 | 8,826.5 μs | 5,785.06 μs | 317.10 μs | 62.5000 | - | - | 559.87 KB |
| EditOperation | 1000 | 297,078.4 μs | 324,635.65 μs | 17,794.38 μs | 13000.0000 | 4000.0000 | - | 109712.27 KB |

At 1,000 operations a fresh generation took 1.61 s and a cached rerun took 8.83 ms. A single rename took 297 ms and allocated about 107 MiB. A changed document still incurs document-level analysis before unchanged artifacts can be reused.

## HTTP

### Matched authentication

On December 16, the same short command completed 40 cases, including the following 12 loopback measurements with matching authorization metadata. Values include the client. Sampling error was wider than the small observed differences. Reproduce on dedicated hardware before making latency claims.

| Scenario | Manual mean | Generated mean | Manual allocation | Generated allocation |
| --- | ---: | ---: | ---: | ---: |
| GET | 129.1 μs | 135.4 μs | 11.52 KB | 11.50 KB |
| Route | 143.8 μs | 144.8 μs | 11.81 KB | 12.09 KB |
| Header | 127.3 μs | 122.1 μs | 11.73 KB | 11.73 KB |
| POST | 144.7 μs | 143.3 μs | 12.18 KB | 12.22 KB |
| Polymorphic | 162.4 μs | 156.7 μs | 12.77 KB | 12.90 KB |
| Validated | 162.1 μs | 159.9 μs | 13.25 KB | 13.41 KB |

### Historical measurements

The table records the original short run. Its manual GET, Route, Validated and Polymorphic endpoints used the default StoreDemo authentication scheme while generated endpoints required StoreRole. The current benchmark copies each endpoint's authorization metadata onto its manual counterpart. The POST and Header baselines also match generated query checks. The [header investigation](#header-investigation) covers request and response headers separately.

Both implementations run over Kestrel loopback and use the Store handlers. The fixture checks HTTP status and the retry header before recording timings. The allocation numbers include the client and server in the benchmark process.

| Method | Scenario | Mean | Error | StdDev | Ratio | RatioSD | Gen0 | Allocated | Alloc Ratio |
| ---------- | ------------ | ---------: | ----------: | ---------: | ------: | --------: | -------: | ----------: | ------------: |
| Manual | GET | 217.9 μs | 99.06 μs | 5.43 μs | 1.00 | 0.03 | - | 8.43 KB | 1.00 |
| Generated | GET | 251.9 μs | 234.83 μs | 12.87 μs | 1.16 | 0.06 | - | 11.57 KB | 1.37 |
|  |  |  |  |  |  |  |  |  |  |
| Manual | Header | 222.8 μs | 151.19 μs | 8.29 μs | 1.00 | 0.05 | - | 8.94 KB | 1.00 |
| Generated | Header | 379.0 μs | 97.91 μs | 5.37 μs | 1.70 | 0.06 | - | 12.11 KB | 1.36 |
|  |  |  |  |  |  |  |  |  |  |
| Manual | Polymorphic | 185.4 μs | 180.00 μs | 9.87 μs | 1.00 | 0.07 | - | 9.72 KB | 1.00 |
| Generated | Polymorphic | 190.0 μs | 32.42 μs | 1.78 μs | 1.03 | 0.05 | 1.2755 | 12.84 KB | 1.32 |
|  |  |  |  |  |  |  |  |  |  |
| Manual | POST | 105.4 μs | 87.23 μs | 4.78 μs | 1.00 | 0.06 | 0.8117 | 9.21 KB | 1.00 |
| Generated | POST | 116.1 μs | 13.29 μs | 0.73 μs | 1.10 | 0.04 | 0.7813 | 12.22 KB | 1.33 |
|  |  |  |  |  |  |  |  |  |  |
| Manual | Route | 113.7 μs | 26.51 μs | 1.45 μs | 1.00 | 0.02 | 0.9191 | 8.73 KB | 1.00 |
| Generated | Route | 119.5 μs | 14.19 μs | 0.78 μs | 1.05 | 0.01 | 0.7622 | 11.83 KB | 1.35 |
|  |  |  |  |  |  |  |  |  |  |
| Manual | Validated | 123.9 μs | 24.48 μs | 1.34 μs | 1.00 | 0.01 | 0.8013 | 10.34 KB | 1.00 |
| Generated | Validated | 136.7 μs | 107.38 μs | 5.89 μs | 1.10 | 0.04 | 0.8681 | 13.43 KB | 1.30 |

## Build overhead

Run `pwsh -File benchmarks/measure-build.ps1` from the repository root. The script copies the sample and library into a unique directory under artifacts, builds once, then takes six alternating Release rebuild measurements. The control compiles a frozen copy of the emitted C# with generation disabled. SDK and Mediator generators still run. Restore is excluded.

| Mode | Rebuilds in seconds | Median in seconds |
| --- | --- | ---: |
| Generation enabled | 20.326, 13.351, 11.622 | 13.351 |
| Frozen generated files | 17.340, 14.110, 9.055 | 14.110 |

Local release checks ran concurrently. The ranges overlap, so this run cannot establish a speed advantage or isolate a small build cost. Repeat on an idle machine before setting a performance threshold.

## Header investigation

The original Header case sends `POST /submissions?queued=true` and checks the 202 response's `Retry-After: 15`. Its 1.70 ratio included different authorization and query validation work. It did not measure incoming header binding. The comparison now reuses the generated authorization metadata on the manual submission route and checks duplicate and empty query values on both paths.

[HeaderBenchmarks](../benchmarks/AutoStack.OpenAPIMediator.Benchmarks/HeaderBenchmarks.cs) adds a request case using `item: red` on Store's simple string header route. Both implementations dispatch to the same Mediator handler. The direct calls run the bound delegate with a new request scope and verify the output. Loopback includes the HTTP client, Kestrel, middleware and routing.

### Windows x64 follow-up

The paired check alternated the execution order of 250-call batches on one running host. After four warmup pairs, the median of 20 generated-to-manual ratios was **0.979 for request binding** and **1.024 for the response case**. Treat these few-percent differences as local observations. The tests do not establish a general advantage for either implementation.

The separate BenchmarkDotNet run used four warmups and ten measured iterations at a target of 300 ms. Times below are means in microseconds. Allocations include the benchmark harness.

| Path | Handwritten | Generated | Allocated per call, manual / generated |
| --- | ---: | ---: | ---: |
| Request delegate | 1.983 | 1.670 | 2.66 / 2.66 KB |
| Request loopback | 265.562 | 109.526 | 7.57 / 7.69 KB |
| Response delegate | 1.377 | 1.248 | 2.02 / 2.02 KB |
| Response loopback | 118.016 | 118.876 | 11.67 / 11.70 KB |

The request loopback difference did not reproduce when alternating batches. The updated original Header benchmark measured 111.5 µs manual and 119.9 µs generated. The matched response loopback ratio was already 1.08 before changing the emitters. The original 1.70 ratio cannot be attributed to header validation.

[Isolated checks](../benchmarks/AutoStack.OpenAPIMediator.Benchmarks/HeaderGuardBenchmarks.cs) measured 38.25 ns for repeated query lookups and 14.84 ns for one pattern match. Checking the two characters in `15` took 2.80 ns with LINQ and 2.27 ns using a span. Both changes retain rejection of invalid values. These nanosecond differences account for only a small part of HTTP latency.

```sh
dotnet run -c Release --no-restore --project benchmarks/AutoStack.OpenAPIMediator.Benchmarks -- --paired-headers
dotnet run -c Release --no-restore --project benchmarks/AutoStack.OpenAPIMediator.Benchmarks -- --filter '*HeaderBenchmarks*' '*HeaderGuardBenchmarks*' '*HttpBenchmarks*Header*' '*HttpBenchmarks*POST*' --inProcess --warmupCount 4 --iterationCount 10 --iterationTime 300 --launchCount 1 --artifacts artifacts/headers-final
```
