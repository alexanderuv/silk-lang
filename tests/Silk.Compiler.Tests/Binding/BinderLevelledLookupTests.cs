using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Levelled lookup: built-in functions sit at an outer level from the program's top-level
/// functions, and a call takes the innermost level that has an applicable candidate.
/// </summary>
public sealed class BinderLevelledLookupTests
{
    private static FunctionSymbol CalledInMain(BoundProgram program, int statement)
    {
        var expression = Assert.IsType<BoundExpressionStatement>(MainOf(program).Body.Statements[statement]).Expression;
        return Assert.IsType<BoundCallExpression>(expression).Function;
    }

    [Fact]
    public void Function_SharingABuiltInsName_IsDeclared()
    {
        var program = AssertNoDiagnostics("""
            func Print(value: Int) { }
            func Main() { }
            """);

        Assert.Contains(program.Functions, f => f.Symbol.Name == "Print" && f.Symbol.CallKind == CallKind.ThisAssembly);
    }

    [Fact]
    public void Function_WithABuiltInsNameAndParameterTypes_IsDeclared()
    {
        var program = AssertNoDiagnostics("""
            func Print(value: String) { }
            func Main() { }
            """);

        Assert.Contains(program.Functions, f => f.Symbol.Name == "Print");
    }

    [Fact]
    public void Call_ApplicableToAUserFunction_ShadowsTheBuiltIn()
    {
        var program = AssertNoDiagnostics("""
            func Print(value: Int) { }
            func Main() {
                Print(1)
            }
            """);

        var function = CalledInMain(program, 0);
        Assert.Equal(CallKind.ThisAssembly, function.CallKind);
        Assert.Equal(TypeSymbol.Int, function.Parameters[0].Type);
    }

    [Fact]
    public void Call_ApplicableToNoUserFunction_FallsBackToTheBuiltIn()
    {
        var program = AssertNoDiagnostics("""
            func Print(value: Int) { }
            func Main() {
                Print("text")
                Print(2.5)
                Print(true)
            }
            """);

        Assert.All([0, 1, 2], statement => Assert.Same(BuiltInFunctions.Print, CalledInMain(program, statement)));
    }

    [Fact]
    public void Call_WithTheBuiltInsParameterTypes_TakesTheUserFunction()
    {
        var program = AssertNoDiagnostics("""
            func Print(value: String) { }
            func Main() {
                Print("text")
                Print(1)
            }
            """);

        Assert.Equal(CallKind.ThisAssembly, CalledInMain(program, 0).CallKind);
        Assert.Same(BuiltInFunctions.Print, CalledInMain(program, 1));
    }

    [Fact]
    public void Call_InsideAUserOverload_CanReachTheBuiltIn()
    {
        var program = AssertNoDiagnostics("""
            func Print(value: Int) {
                Print("int $value")
            }
            func Main() { }
            """);

        var print = program.Functions.Single(f => f.Symbol.Name == "Print");
        var call = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(print.Body.Statements[0]).Expression);
        Assert.Same(BuiltInFunctions.Print, call.Function);
    }

    [Fact]
    public void Call_AmbiguousAtTheUserLevel_DoesNotFallBackToTheBuiltIn()
    {
        var (program, _) = Bind("""
            func Print(value: Long) { }
            func Print(value: Double) { }
            func Main() {
                let n: Int = 1
                Print(n)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.AmbiguousCall, diagnostic.Descriptor);
        Assert.Equal(
            ["Candidate: Print(value: Long)", "Candidate: Print(value: Double)"],
            diagnostic.Notes.Select(n => n.Message));
    }

    [Fact]
    public void Call_ApplicableAtNoLevel_ListsTheCandidatesOfEveryLevel()
    {
        var (program, source) = Bind("""
            func Print(a: Int, b: Int) { }
            func Main() {
                Print()
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.NoMatchingOverload, diagnostic.Descriptor);
        Assert.Equal("No overload of 'Print' accepts these arguments", diagnostic.Message);
        Assert.Equal(
            [("Candidate: Print(a: Int, b: Int)", (1, 6)), ("Candidate: built-in Print(value: Any)", (3, 5))],
            diagnostic.Notes.Select(n => (n.Message, source.GetLineAndColumn(n.Span.Start))));
    }

    [Fact]
    public void Call_WithAnUndefinedArgument_ReportsOnlyThatAndDoesNotFallBack()
    {
        var (program, _) = Bind("""
            func Print(value: Int) { }
            func Print(value: String) { }
            func Main() {
                Print(missing)
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UndefinedIdentifier, diagnostic.Descriptor);
        // The user level is ambiguous for an erroneous argument; falling back would have
        // bound a call to the built-in.
        var statement = Assert.IsType<BoundExpressionStatement>(MainOf(program).Body.Statements[0]);
        Assert.IsType<BoundErrorExpression>(statement.Expression);
    }

    [Fact]
    public void DefaultValue_ReferringToAnEarlierParameter_ResolvesThroughTheLevels()
    {
        var program = AssertNoDiagnostics("""
            func Print(value: Int): String = "int"
            func Label(value: Int, text: String = Print(value), other: Int = if true { Print(text); 1 } else { 0 }) { }
            func Main() { }
            """);

        var label = program.Functions.Single(f => f.Symbol.Name == "Label");
        var first = Assert.IsType<BoundCallExpression>(label.Defaults[1]);
        // Print is the only built-in and returns Unit, which no parameter can have, so
        // the default reaches it through a block.
        var block = Assert.IsType<BoundBlockExpression>(Assert.IsType<BoundIfExpression>(label.Defaults[2]).Then);
        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(block.Statements));
        var second = Assert.IsType<BoundCallExpression>(statement.Expression);
        Assert.Equal(CallKind.ThisAssembly, first.Function.CallKind);
        Assert.Same(BuiltInFunctions.Print, second.Function);
    }

    [Fact]
    public void Call_FittingOnlyAUserFunctionByArity_IsCheckedAgainstIt()
    {
        var diagnostic = AssertSingleError("""
            func Print(a: Int, b: Int) { }
            func Main() {
                Print(1, "two")
            }
            """, DiagnosticDescriptors.Binder.ArgumentTypeMismatch, 3, 14);

        Assert.Contains("'b'", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Call_FittingOnlyTheBuiltInByArity_IsCheckedAgainstIt()
    {
        AssertSingleError("""
            func Print(a: Int, b: Int) { }
            func Main() {
                Print(value: Print("x"))
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 3, 18);
    }

    [Fact]
    public void Call_WithAnArgumentWithoutAValue_ReportsOnlyThat()
    {
        AssertSingleError("""
            func Print(value: Int) { }
            func Main() {
                Print(Print("x"))
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 3, 11);
    }

    [Fact]
    public void LocalVariable_SharingTheName_DoesNotHideTheFunctions()
    {
        var program = AssertNoDiagnostics("""
            func Print(value: Int) { }
            func Main() {
                let Print = 3
                Print("hi")
                Print(Print)
            }
            """);

        Assert.Same(BuiltInFunctions.Print, CalledInMain(program, 1));
        Assert.Equal(CallKind.ThisAssembly, CalledInMain(program, 2).CallKind);
    }

    [Fact]
    public void LocalVariable_SharingABuiltInsName_DoesNotHideTheBuiltIn()
    {
        var program = AssertNoDiagnostics("""
            func Main() {
                let Print = 3
                Print("hi")
            }
            """);

        Assert.Same(BuiltInFunctions.Print, CalledInMain(program, 1));
    }

    [Fact]
    public void Parameter_SharingTheName_DoesNotHideTheFunctions()
    {
        var program = AssertNoDiagnostics("""
            func Print(value: Int) { }
            func Show(Print: String) {
                Print(Print)
                Print(1)
            }
            func Main() { }
            """);

        var show = program.Functions.Single(f => f.Symbol.Name == "Show");
        var calls = show.Body.Statements
            .Select(statement => Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(statement).Expression).Function)
            .ToList();
        Assert.Same(BuiltInFunctions.Print, calls[0]);
        Assert.Equal(CallKind.ThisAssembly, calls[1].CallKind);
    }

    [Fact]
    public void LocalVariable_SharingTheName_WhenNoFunctionFits_ReportsNoMatchingOverload()
    {
        var (program, source) = Bind("""
            func Print(a: Int, b: Int) { }
            func Main() {
                let Print = 3
                Print()
            }
            """);

        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.NoMatchingOverload, diagnostic.Descriptor);
        Assert.Equal((4, 5), source.GetLineAndColumn(diagnostic.Span.Start));
        Assert.Equal(
            ["Candidate: Print(a: Int, b: Int)", "Candidate: built-in Print(value: Any)"],
            diagnostic.Notes.Select(n => n.Message));
    }

    [Fact]
    public void LocalVariable_WithNoFunctionOfItsName_IsNotCallable()
    {
        var diagnostic = AssertSingleError("""
            func Main() {
                let count = 1
                count(2)
            }
            """, DiagnosticDescriptors.Binder.NotCallable, 3, 5);

        Assert.Equal("'count' is a variable of type 'Int' and cannot be called", diagnostic.Message);
    }

    [Fact]
    public void Parameter_WithNoFunctionOfItsName_IsNotCallable()
    {
        var diagnostic = AssertSingleError("""
            func Show(count: Int) {
                count(1)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.NotCallable, 2, 5);

        Assert.Equal("'count' is a parameter of type 'Int' and cannot be called", diagnostic.Message);
    }

    [Fact]
    public void ErroneousVariable_WithNoFunctionOfItsName_ReportsOnlyItsOwnError()
    {
        AssertSingleError("""
            func Main() {
                let x = nope
                x(1)
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 2, 13);
    }

    [Fact]
    public void ErroneousParameter_WithNoFunctionOfItsName_ReportsOnlyItsOwnError()
    {
        AssertSingleError("""
            func Show(x: Nope) {
                x(1)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UndefinedType, 1, 14);
    }

    [Fact]
    public void Call_TiedAtTheUserLevel_IsBrokenByDefaultsWithinThatLevel()
    {
        var program = AssertNoDiagnostics("""
            func Print(value: Int) { }
            func Print(value: Int, fill: Int = 0) { }
            func Main() {
                Print(1)
                Print("text")
            }
            """);

        var first = CalledInMain(program, 0);
        Assert.Equal(CallKind.ThisAssembly, first.CallKind);
        Assert.Single(first.Parameters);
        Assert.Same(BuiltInFunctions.Print, CalledInMain(program, 1));
    }
}
