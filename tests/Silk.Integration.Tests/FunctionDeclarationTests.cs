using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class FunctionDeclarationTests
{
    [Fact]
    public void ExpressionBodiedFunction_InfersItsReturnType()
    {
        AssertRuns("""
            func Five() = 5
            func Main() {
                Print(Five())
            }
            """, "5\n");
    }

    [Fact]
    public void InferredStringAndUnitBodies_Run()
    {
        AssertRuns("""
            func Greeting() = "hi"
            func Say(s: String) = Print(s)
            func Main() {
                Say(Greeting())
            }
            """, "hi\n");
    }

    [Fact]
    public void MainReturningInt_BecomesTheExitCode()
    {
        var result = Run("""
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
