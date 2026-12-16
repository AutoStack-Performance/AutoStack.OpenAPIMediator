using AutoStack.OpenAPIMediator.Benchmarks;
using BenchmarkDotNet.Running;

if (args is ["--paired-headers"])
{
    await HeaderBenchmarks.RunPaired();
    return;
}

var summaries = BenchmarkSwitcher.FromAssembly(typeof(GeneratorBenchmarks).Assembly).Run(args);
foreach (var summary in summaries)
{
    if (summary.HasCriticalValidationErrors || summary.Reports.Any(report => !report.Success))
        Environment.ExitCode = 1;
}
