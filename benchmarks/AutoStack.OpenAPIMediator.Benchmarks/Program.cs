using AutoStack.OpenAPIMediator.Benchmarks;
using BenchmarkDotNet.Running;

if (args is ["--paired-headers"])
{
    await HeaderBenchmarks.RunPaired();
    return;
}

BenchmarkSwitcher.FromAssembly(typeof(AutoStack.OpenAPIMediator.Benchmarks.GeneratorBenchmarks).Assembly).Run(args);
