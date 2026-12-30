using BenchmarkDotNet.Running;

namespace Runnel.Perf.Tests;

public static class Program
{
    // dotnet run -c Release --project tests/Runnel.Perf.Tests -- --filter *
    public static void Main(string[] args) => BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}