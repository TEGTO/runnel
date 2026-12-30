using BenchmarkDotNet.Running;
using Runnel.Tests.Shared;

namespace Runnel.Perf.Tests;

public static class Program
{
    // dotnet run -c Release --project tests/Runnel.Perf.Tests -- --filter *
    // dotnet run -c Release --project tests/Runnel.Perf.Tests -- --make-repository <folder>
    public static void Main(string[] args)
    {
        if (args is ["--make-repository", var folder])
        {
            _ = ReferenceRepository.Create(folder);
            return;
        }

        _ = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
    }
}