using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Testing.ProgramRunner;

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
    public async Task InferredReturnType_OfACalleeDeclaredAfterItsCaller_Runs()
    {
        await AssertRunsAsync("""
            func Main() {
                Print(Twice(Base()))
            }
            func Twice(n: Int) = n * 2
            func Base() = 21
            """, "42\n");
    }

    [Fact]
    public async Task MutualRecursion_WithOneAnnotation_Runs()
    {
        await AssertRunsAsync("""
            func IsEven(n: Int) = n == 0 || IsOdd(n - 1)
            func IsOdd(n: Int): Bool = n != 0 && IsEven(n - 1)
            func Main() {
                Print(IsEven(4))
                Print(IsOdd(4))
            }
            """, "true\nfalse\n");
    }

    [Fact]
    public void MutualRecursion_WithoutAnnotations_ProducesNoAssembly()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func IsEven(n: Int) = n == 0 || IsOdd(n - 1)
            func IsOdd(n: Int) = n != 0 && IsEven(n - 1)
            func Main() {
                Print(IsEven(4))
            }
            """);
        Assert.Equal(
            [
                (DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred.Id, "'IsEven' calls 'IsOdd' here", (1, 33)),
                (DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred.Id, "'IsOdd' calls 'IsEven' here", (2, 32)),
            ],
            diagnostics.Select(d => (d.Descriptor.Id, Assert.Single(d.Notes).Message, source.GetLineAndColumn(d.Notes[0].Span.Start))));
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

    [Fact]
    public void UnitParameters_ReportOneErrorEach_AndNoInternalError()
    {
        AssertDiagnostics("""
            func F(a: Unit, b: Unit) = 1
            func Main() {
                Print(F(Print(1), 2))
            }
            """,
            $"{DiagnosticDescriptors.Binder.UnitParameter.Id} 1:11: Parameter 'a' cannot have type 'Unit'",
            $"{DiagnosticDescriptors.Binder.UnitParameter.Id} 1:20: Parameter 'b' cannot have type 'Unit'");
    }

    [Fact]
    public void UnitVariables_ReportOneErrorEach_AndNoInternalError()
    {
        AssertDiagnostics("""
            func Main() {
                let a: Unit
                let b: Unit = Print(1)
                Print(b)
            }
            """,
            $"{DiagnosticDescriptors.Binder.UnitVariable.Id} 2:12: Variable 'a' cannot have type 'Unit'",
            $"{DiagnosticDescriptors.Binder.UnitVariable.Id} 3:12: Variable 'b' cannot have type 'Unit'");
    }

    [Fact]
    public async Task UnitReturnTypes_ExplicitAndInferred_Run()
    {
        await AssertRunsAsync("""
            func G(): Unit {
                Print(0)
            }
            func H() = Print(1)
            func Main() {
                G()
                H()
            }
            """, "0\n1\n");
    }

    /// <summary>
    /// Whether <c>D</c> inherits the default values that its call of <c>G</c> needs is not known while the types are inferred, and the
    /// binding of the call that is kept uses another <c>G</c>.
    /// </summary>
    [Fact]
    public void ErrorInABodyThatOnlyATrialNeeds_IsReported() => AssertDiagnostics("""
        interface B {
            func F(n: Int = 8): String
            func G(n: Int = 8): String
        }
        interface J : B {
            override func B.F(n: Int) = "J"
            override func B.G(n: Int) = "J"
        }
        open class V {
            func G() = "none"
        }
        open class X : V() {
            func F(n: Int) = "${D().T()}"
            func G(n: Int) = Make(nope ? 1 : 2)
        }
        func Make(n: Int): Any = n
        class D : X(), J {
            func T() = Id(true ? self.G() : "x")
        }
        func Id(s: String) = s
        func Id(n: Int) = "Int"
        func Main() {
            Print("${D().F(1)}")
        }
        """,
        "SILK2001 14:27: The name 'nope' does not exist in the current context");
}
