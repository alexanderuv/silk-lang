using System.Globalization;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The harness runs programs in the test process, each with its own output.
/// </summary>
public sealed class ProgramRunnerTests
{
    [Fact]
    public async Task ProgramsRunningAtTheSameTime_EachCaptureOnlyTheirOwnOutput()
    {
        var runs = Enumerable.Range(0, 16).Select(n => RunAsync($$"""
            func Main() {
                for i in 1...50 { Print({{n}}) }
            }
            """));

        var results = await Task.WhenAll(runs);

        Assert.All(results.Index(), run => Assert.Equal(string.Concat(Enumerable.Repeat($"{run.Index}\n", 50)), run.Item.Output));
    }

    [Fact]
    public async Task ThrowingProgram_KeepsItsOutputUpToTheException()
    {
        var result = await RunAsync("""
            func Main() {
                Print("before")
                let zero = 0
                Print(1 / zero)
                Print("after")
            }
            """);

        Assert.Equal("before\n", result.Output);
        Assert.IsType<DivideByZeroException>(result.Exception);
        Assert.Null(result.ExitCode);
    }

    [Fact]
    public async Task Culture_StaysWithTheRun()
    {
        var before = CultureInfo.CurrentCulture;

        var result = await RunAsync("""
            func Main() {
                Print(1.5)
            }
            """, CultureInfo.GetCultureInfo("de-DE"));

        Assert.Null(result.Exception);
        Assert.Same(before, CultureInfo.CurrentCulture);
    }
}
