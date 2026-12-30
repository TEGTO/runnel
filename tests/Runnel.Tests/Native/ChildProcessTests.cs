using Runnel.Native;

namespace Runnel.Tests.Native;

public sealed class ChildProcessTests
{
    [TestCase("plain", "\"plain\"")]
    [TestCase("", "\"\"")]
    [TestCase("two words", "\"two words\"")]
    [TestCase("a\"b", "\"a\\\"b\"")]
    [TestCase("folder\\", "\"folder\\\\\"")]
    [TestCase("a\\b", "\"a\\b\"")]
    [TestCase("a\\\"b", "\"a\\\\\\\"b\"")]
    public void CommandLine_Argument_IsQuotedForTheOtherProgram(string argument, string expected) =>
        Assert.That(ChildProcess.CommandLine(["x", argument]), Is.EqualTo("\"x\" " + expected));

    [Test]
    public void Environment_ReplacedVariable_AppearsOnce()
    {
        var variables = ChildProcess.Environment(("path", "new"), ("RUNNEL_TEST", "1")).Split('\0');

        using (Assert.EnterMultipleScope())
        {
            Assert.That(variables.Where(v => v.StartsWith("PATH=", StringComparison.OrdinalIgnoreCase)).Select(v => v[5..]), Is.EqualTo(["new"]));
            Assert.That(variables, Does.Contain("RUNNEL_TEST=1"));
            Assert.That(variables[^2..], Is.EqualTo(["", ""]));
        }
    }
}