using Runnel.App;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Runnel.Integration.Tests.App;

public sealed partial class SingleInstanceTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private string _name = null!;

    [SetUp]
    public void SetUp() => _name = $"Runnel.Test.{Guid.NewGuid():N}";

    [Test]
    public void Claim_SecondCopy_HandsItsFoldersToTheFirst()
    {
        using var first = SingleInstance.Claim(_name, [], Timeout);
        string[]? received = null;
        first!.Listen(paths => received = paths);

        var second = Task.Run(() => SingleInstance.Claim(_name, [@"C:\проєкт", @"C:\b"], Timeout));
        PumpUntil(() => second.IsCompleted);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.Result, Is.Null);
            Assert.That(received, Is.EqualTo([@"C:\проєкт", @"C:\b"]));
        }
    }

    [Test]
    public void Claim_FirstCopyNeverListens_OpensItsOwnWindowAfterAWhile()
    {
        using var first = SingleInstance.Claim(_name, [], Timeout);

        using var second = SingleInstance.Claim(_name, [], TimeSpan.FromMilliseconds(100));
        second!.Listen(_ => { });

        Assert.That(second, Is.Not.Null);
    }

    [Test]
    public void Claim_FirstCopyEnded_TakesOver()
    {
        SingleInstance.Claim(_name, [], Timeout)!.Dispose();
        var clock = Stopwatch.StartNew();

        using var second = SingleInstance.Claim(_name, [], Timeout);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.Not.Null);
            Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(1)));
        }
    }

    private static void PumpUntil(Func<bool> done)
    {
        var clock = Stopwatch.StartNew();
        while (!done())
        {
            Assert.That(clock.Elapsed, Is.LessThan(Timeout));
            _ = PeekMessageW(out _, 0, 0, 0, 0);
            Thread.Sleep(1);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(out Message message, nint window, uint first, uint last, uint remove);
}