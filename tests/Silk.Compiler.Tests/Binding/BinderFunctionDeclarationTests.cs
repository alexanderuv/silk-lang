using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Function declaration rules: return-type inference for expression bodies
/// (spec 3.6) and entry-point validation.
/// </summary>
public sealed class BinderFunctionDeclarationTests
{
    private static TypeSymbol ReturnTypeOf(BoundProgram program, string name)
        => program.Functions.Single(f => f.Symbol.Name == name).Symbol.ReturnType;

    // ---- Return-type inference ----

    [Theory]
    [InlineData("5", "Int")]
    [InlineData("\"s\"", "String")]
    [InlineData("true", "Bool")]
    [InlineData("Print(\"x\")", "Unit")]
    public void ExpressionBody_WithoutAnnotation_InfersTheBodyType(string body, string expectedType)
    {
        var program = AssertNoDiagnostics($$"""
            func F() = {{body}}
            func Main() {
                F()
            }
            """);

        Assert.Equal(expectedType, ReturnTypeOf(program, "F").Name);
    }

    [Fact]
    public void InferredReturnType_IsVisibleToCallersBoundBeforeTheCallee()
    {
        var program = AssertNoDiagnostics("""
            func Main() {
                let x: Int = Later()
                Print(x)
            }
            func Later() = 1
            """);

        Assert.Same(TypeSymbol.Int, ReturnTypeOf(program, "Later"));
    }

    [Fact]
    public void InferredReturnType_ChainsThroughOtherInferredFunctions()
    {
        var program = AssertNoDiagnostics("""
            func A() = B()
            func B() = "b"
            func Main() = Print(A())
            """);

        Assert.Same(TypeSymbol.String, ReturnTypeOf(program, "A"));
    }

    // ---- Function order ----

    [Fact]
    public void Functions_AreInSourceOrder_WhenALaterFunctionIsBoundOnDemandFirst()
    {
        var program = AssertNoDiagnostics("""
            func A() = C()
            func B() = 2
            func C() = D()
            func D() = 4
            func Main() = Print(A())
            """);

        Assert.Equal(
            ["A", "B", "C", "D", "Main"],
            program.Functions.Select(f => f.Symbol.Name));
    }

    [Fact]
    public void InferredReturnType_IsCheckedAtCallSites()
    {
        AssertSingleError("""
            func Name() = "n"
            func Main() {
                let x: Int = Name()
            }
            """, DiagnosticDescriptors.Binder.TypeMismatch, 3, 18);
    }

    [Fact]
    public void ExpressionBody_AnnotationDisagreeingWithBody_ReportsTypeMismatch()
    {
        var d = AssertSingleError("""
            func F(): Bool = "s"
            func Main() {
                F()
            }
            """, DiagnosticDescriptors.Binder.TypeMismatch, 1, 18);
        Assert.Equal("Cannot convert type 'String' to 'Bool'", d.Message);
    }

    [Fact]
    public void RecursiveExpressionBody_WithoutAnnotation_RequiresAnnotation()
    {
        var d = AssertSingleError("""
            func F() = F()
            func Main() {
                F()
            }
            """, DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred, 1, 6);
        Assert.Equal(
            "The return type of 'F' cannot be inferred because its body depends on it; add a return type annotation",
            d.Message);
    }

    [Fact]
    public void MutuallyRecursiveExpressionBodies_WithoutAnnotations_ReportEachFunctionAtItsName()
    {
        var (program, diagnostics, source) = Analyze("""
            func F() = G()
            func G() = F()
            func Main() {
                F()
            }
            """);

        Assert.Equal(
            [
                ("SILK2028", (1, 6), "The return type of 'F' cannot be inferred because its body depends on it; add a return type annotation"),
                ("SILK2028", (2, 6), "The return type of 'G' cannot be inferred because its body depends on it; add a return type annotation"),
            ],
            diagnostics.Select(d => (d.Descriptor.Id, source.GetLineAndColumn(d.Span.Start), d.Message)));
        Assert.Same(TypeSymbol.Error, ReturnTypeOf(program, "F"));
        Assert.Same(TypeSymbol.Error, ReturnTypeOf(program, "G"));
    }

    [Theory]
    [InlineData("func A() = B()\nfunc B() = C() + A()\nfunc C() = B()")]
    [InlineData("func C() = B()\nfunc B() = C() + A()\nfunc A() = B()")]
    public void OverlappingCycles_ReportEveryFunctionInThem(string functions)
    {
        var (program, diagnostics, source) = Analyze($"{functions}\nfunc Main() {{ }}");

        Assert.Equal(
            [
                ("SILK2028", "A", "The return type of 'A' cannot be inferred because its body depends on it; add a return type annotation"),
                ("SILK2028", "B", "The return type of 'B' cannot be inferred because its body depends on it; add a return type annotation"),
                ("SILK2028", "C", "The return type of 'C' cannot be inferred because its body depends on it; add a return type annotation"),
            ],
            diagnostics.Select(d => (d.Descriptor.Id, source.GetText(d.Span), d.Message)).Order());
        Assert.All(program.Functions.Where(f => f.Symbol.Name != "Main"), f => Assert.Same(TypeSymbol.Error, f.Symbol.ReturnType));
    }

    [Fact]
    public void FunctionCallingIntoACycle_IsNotReported_AndHasTheErrorType()
    {
        var (program, diagnostics, source) = Analyze("""
            func K() = F() + 1
            func F() = G()
            func G() = F()
            func Main() { }
            """);

        Assert.Equal(["F", "G"], diagnostics.Select(d => source.GetText(d.Span)));
        Assert.Same(TypeSymbol.Error, ReturnTypeOf(program, "K"));
    }

    [Fact]
    public void CycleThroughAnOverload_ReportsOnlyTheOverloadInIt()
    {
        var (program, diagnostics, source) = Analyze("""
            func F() = G("x")
            func F(s: String) = 1
            func G(s: String) = F()
            func Main() { }
            """);

        Assert.Equal([(1, 6), (3, 6)], diagnostics.Select(d => source.GetLineAndColumn(d.Span.Start)));
        Assert.Same(TypeSymbol.Int, program.Functions.Single(f => f.Symbol.Name == "F" && f.Symbol.Parameters.Count == 1).Symbol.ReturnType);
    }

    [Theory]
    [InlineData("func F() = G()", "func G() = 1")]
    [InlineData("func F() = G()", "func G() = F()")]
    [InlineData("func F(a: Int = G()) = a", "func G() = F(1)")]
    [InlineData("func F() = G()", "func G(a: Int = F()) = a")]
    [InlineData("func F() = if true { G() } else { 1 }", "func G() = F() + 1")]
    public void TwoFunctions_DeclaredInEitherOrder_GetTheSameTypesAndDiagnostics(string first, string second)
    {
        var inOrder = Outcome($"{first}\n{second}\nfunc Main() {{ }}");
        var swapped = Outcome($"{second}\n{first}\nfunc Main() {{ }}");

        Assert.Equal(inOrder.Types, swapped.Types);
        Assert.Equal(inOrder.Diagnostics.Order(), swapped.Diagnostics.Order());

        static (IEnumerable<(string, string)> Types, IEnumerable<(string, string)> Diagnostics) Outcome(string source)
        {
            var (program, diagnostics, _) = Analyze(source);
            return (
                [.. program.Functions.Select(f => (f.Symbol.Name, f.Symbol.ReturnType.Name)).Order()],
                [.. diagnostics.Select(d => (d.Descriptor.Id, d.Message))]);
        }
    }

    [Fact]
    public void RecursiveExpressionBody_WithAnnotation_IsValid()
    {
        AssertNoDiagnostics("""
            func F(): Int = F()
            func Main() {
                F()
            }
            """);
    }

    // ---- Parameter types ----

    [Fact]
    public void UnitParameter_ReportsDiagnosticAtItsTypeAnnotation()
    {
        var d = AssertSingleError("""
            func F(u: Unit) { }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnitParameter, 1, 11);
        Assert.Equal("Parameter 'u' cannot have type 'Unit'", d.Message);
    }

    [Fact]
    public void UnitParameter_TakesTheErrorType_AndTheFunctionIsStillDeclared()
    {
        var (program, _, _) = Analyze("""
            func F(n: Int, u: Unit) { }
            func Main() { }
            """);

        var function = Assert.Single(program.Functions, f => f.Symbol.Name == "F").Symbol;
        Assert.Equal([TypeSymbol.Int, TypeSymbol.Error], function.Parameters.Select(p => p.Type));
    }

    [Fact]
    public void TwoUnitParameters_ReportOneDiagnosticEach()
    {
        var (_, diagnostics, source) = Analyze("""
            func F(a: Unit, b: Unit) { }
            func Main() { }
            """);

        Assert.Equal(
            [(1, 11, "Parameter 'a' cannot have type 'Unit'"), (1, 20, "Parameter 'b' cannot have type 'Unit'")],
            diagnostics.Select(d =>
            {
                Assert.Equal(DiagnosticDescriptors.Binder.UnitParameter, d.Descriptor);
                var (line, column) = source.GetLineAndColumn(d.Span.Start);
                return (line, column, d.Message);
            }));
    }

    [Theory]
    [InlineData("F(1)")]
    [InlineData("F(Print(1))")]
    [InlineData("F(u: \"s\")")]
    [InlineData("Print(F(1))")]
    public void CallToAFunctionWithAUnitParameter_ReportsNothingMore(string call)
    {
        AssertSingleError($$"""
            func F(u: Unit) = 1
            func Main() {
                {{call}}
            }
            """, DiagnosticDescriptors.Binder.UnitParameter, 1, 11);
    }

    [Theory]
    [InlineData("func F(u: Unit) = Print(u)")]
    [InlineData("func F(u: Unit = Print(1)) { }")]
    public void UnitParameter_UsedInTheFunction_ReportsNothingMore(string function)
    {
        AssertSingleError($"{function}\nfunc Main() {{ }}", DiagnosticDescriptors.Binder.UnitParameter, 1, 11);
    }

    [Theory]
    [InlineData("func G(): Unit { }")]
    [InlineData("func G() = Print(1)")]
    public void UnitReturnType_IsValid(string function)
    {
        var program = AssertNoDiagnostics($"{function}\nfunc Main() = G()");

        Assert.Same(TypeSymbol.Unit, ReturnTypeOf(program, "G"));
    }

    // ---- Main validation ----

    [Fact]
    public void Main_WithParameters_ReportsDiagnostic()
    {
        var d = AssertSingleError("""
            func Main(x: Int) {
            }
            """, DiagnosticDescriptors.Binder.MainHasParameters, 1, 11);
        Assert.Equal("The entry point 'Main' must not declare parameters", d.Message);
    }

    [Fact]
    public void Main_ReturningString_ReportsDiagnosticAtReturnType()
    {
        var d = AssertSingleError("""
            func Main(): String {
                return "x"
            }
            """, DiagnosticDescriptors.Binder.MainInvalidReturnType, 1, 14);
        Assert.Equal("The entry point 'Main' must return 'Unit' or 'Int', not 'String'", d.Message);
    }

    [Fact]
    public void Main_WithInferredStringReturn_ReportsDiagnosticAtName()
    {
        AssertSingleError("""
            func Main() = "x"
            """, DiagnosticDescriptors.Binder.MainInvalidReturnType, 1, 6);
    }

    [Fact]
    public void Main_ReturningInt_IsValid()
    {
        var program = AssertNoDiagnostics("""
            func Main(): Int {
                return 0
            }
            """);

        Assert.Same(TypeSymbol.Int, MainOf(program).Symbol.ReturnType);
    }
}
