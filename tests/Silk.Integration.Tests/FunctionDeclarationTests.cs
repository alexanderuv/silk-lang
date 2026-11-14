using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class FunctionDeclarationTests
{
    [Fact]
    public async Task ExpressionBodiedFunction_InfersItsReturnType()
    {
        await AssertRunsAsync("""
            func Five() = 5
            func Main() {
                Print(Five())
            }
            """, "5\n");
    }

    [Fact]
    public async Task InferredStringAndUnitBodies_Run()
    {
        await AssertRunsAsync("""
            func Greeting() = "hi"
            func Say(s: String) = Print(s)
            func Main() {
                Say(Greeting())
            }
            """, "hi\n");
    }

    [Fact]
    public async Task MainReturningInt_BecomesTheExitCode()
    {
        var result = await RunAsync("""
            func Main(): Int {
                Print("bye")
                return 3
            }
            """);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal("bye\n", result.Output);
    }

    [Fact]
    public void MainWithParameters_ProducesNoAssembly()
    {
        var (diagnostics, _) = CompileWithErrors("""
            func Main(x: Int) {
            }
            """);
        Assert.Contains(diagnostics, d => d.Descriptor.Id == DiagnosticDescriptors.Binder.MainHasParameters.Id);
    }

    [Fact]
    public void MainReturningString_ProducesNoAssembly()
    {
        var (diagnostics, _) = CompileWithErrors("""
            func Main(): String {
                return "x"
            }
            """);
        Assert.Contains(diagnostics, d => d.Descriptor.Id == DiagnosticDescriptors.Binder.MainInvalidReturnType.Id);
    }
}
