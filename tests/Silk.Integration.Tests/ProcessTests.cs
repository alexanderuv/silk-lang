using Silk.Testing;

namespace Silk.Integration.Tests;

/// <summary>
/// The programs that run as <c>dotnet</c> processes, for what only a process shows. Every other
/// integration test runs its program in the test process; the CLI test that runs the CLI's
/// output is the only other process run.
/// </summary>
public sealed class ProcessTests
{
    [Fact]
    public async Task Assembly_RunsWithTheRuntimeConfigWrittenBesideIt()
    {
        var result = await ProcessRunner.RunAsync("""
            func Main() {
                Print("Hello, World!")
            }
            """);

        Assert.Empty(result.Error);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("Hello, World!\n", result.Output);
    }

    [Fact]
    public async Task MainReturningInt_BecomesTheProcessExitCode()
    {
        var result = await ProcessRunner.RunAsync("""
            func Main(): Int {
                Print("bye")
                return 3
            }
            """);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("bye\n", result.Output);
    }

    /// <summary>
    /// .NET compiles a method on the stack of the thread that calls it, and the main thread of a
    /// process has more of it than the thread the harness runs a program on.
    /// </summary>
    [Fact]
    public async Task ChainOfThousandsOfCalls_Runs()
    {
        var chain = string.Concat(Enumerable.Repeat(".Append(1)", 8_000));

        var result = await ProcessRunner.RunAsync($$"""
            func Main() {
                Print(System.Text.StringBuilder(){{chain}}.Length)
            }
            """);

        Assert.Empty(result.Error);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("8000\n", result.Output);
    }

    [Fact]
    public async Task UnhandledException_EndsTheProcessWithAFailureAndReportsTheException()
    {
        var result = await ProcessRunner.RunAsync("""
            func Main() {
                Print("before")
                let zero = 0
                Print(1 / zero)
            }
            """);

        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal("before\n", result.Output);
        Assert.Contains("DivideByZeroException", result.Error, StringComparison.Ordinal);
    }
}
