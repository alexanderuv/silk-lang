using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Semantic checks the binder must perform so that ill-formed programs are
/// rejected at compile time instead of producing unverifiable IL.
/// Each test asserts the diagnostic id and its (1-based) line:column.
/// </summary>
public sealed class BinderDiagnosticTests
{
    // ---- Bug 1: parameters bind to a dedicated parameter expression ----

    [Fact]
    public void ParameterReference_BindsToBoundParameterExpression()
    {
        var (program, _) = Bind("""
            func Echo(a: Int, s: String) {
                Print(s)
            }
            func Main() {
                Echo(1, "x")
            }
            """);

        Assert.Empty(program.Diagnostics);
        var echo = program.Functions.Single(f => f.Symbol.Name == "Echo");
        var stmt = Assert.IsType<BoundExpressionStatement>(echo.Body.Statements[0]);
        var call = Assert.IsType<BoundCallExpression>(stmt.Expression);
        var arg = Assert.IsType<BoundParameterExpression>(call.Arguments[0]);
        Assert.Same(echo.Symbol.Parameters[1], arg.Parameter);
        Assert.Equal(1, arg.Parameter.Ordinal);
        Assert.Same(TypeSymbol.String, arg.Type);
    }

    // ---- Bug 2: Print accepts a value of any type ----

    [Fact]
    public void Print_AcceptsAValueOfEveryBuiltInType()
    {
        AssertNoDiagnostics("""
            func Main() {
                let b: Byte = 1
                let u: UInt64 = 2
                Print(1)
                Print(2L)
                Print(b)
                Print(u)
                Print(1.5)
                Print(1.5f)
                Print('c')
                Print("s")
                Print(true)
            }
            """);
    }

    [Fact]
    public void UnsupportedExpression_IsDescribedInWords()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = { 1 }
            }
            """, DiagnosticDescriptors.Binder.UnsupportedExpression, 2, 13);
        Assert.Equal("A lambda expression is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void UnsupportedMemberAccess_IsDescribedInWords()
    {
        var d = AssertSingleError("""
            func Main() {
                let s = "a"
                let n = s?.Length
            }
            """, DiagnosticDescriptors.Binder.UnsupportedExpression, 3, 13);
        Assert.Equal("A member access is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void UnsupportedCallee_IsDescribedInWords()
    {
        var d = AssertSingleError("""
            func Main() {
                let s = "a"
                s?.Trim()
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 3, 5);
        Assert.Equal("Calling a member is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void CallingTheResultOfACall_IsReportedAsNotCallable()
    {
        var d = AssertSingleError("""
            func G(): Int { return 1 }
            func Main() {
                G()()
            }
            """, DiagnosticDescriptors.Binder.NotCallableValue, 3, 5);
        Assert.Equal("A value of type 'Int' cannot be called", d.Message);
        Assert.Equal("G()".Length, d.Span.Length);
    }

    [Fact]
    public void CallingTheResultOfAUnitCall_IsReportedAsNotCallable()
    {
        var d = AssertSingleError("""
            func F() { }
            func Main() {
                F()()
            }
            """, DiagnosticDescriptors.Binder.NotCallableValue, 3, 5);
        Assert.Equal("A value of type 'Unit' cannot be called", d.Message);
    }

    [Fact]
    public void CallingTheResultOfANonCallableCall_ReportsOnlyTheInnerCall()
    {
        var d = AssertSingleError("""
            func Main() {
                1()()
            }
            """, DiagnosticDescriptors.Binder.NotCallableValue, 2, 5);
        Assert.Equal("A value of type 'Int' cannot be called", d.Message);
        Assert.Equal(1, d.Span.Length);
    }

    [Fact]
    public void CallingOtherExpression_IsDescribedInWords()
    {
        var d = AssertSingleError("""
            func F() { }
            func Main() {
                (F)()
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 3, 5);
        Assert.Equal("Calling a parenthesized expression is not yet supported by the compiler", d.Message);
    }

    [Theory]
    [InlineData("1()", "Int")]
    [InlineData("\"s\"()", "String")]
    [InlineData("true()", "Bool")]
    [InlineData("'c'()", "Char")]
    [InlineData("(1)()", "Int")]
    [InlineData("(1 + 2)()", "Int")]
    [InlineData("((1))()", "Int")]
    public void CallingAValueOfANonCallableType_IsReportedAtTheCallee(string call, string type)
    {
        var d = AssertSingleError($$"""
            func Main() {
                {{call}}
            }
            """, DiagnosticDescriptors.Binder.NotCallableValue, 2, 5);
        Assert.Equal($"A value of type '{type}' cannot be called", d.Message);
        Assert.Equal(call.LastIndexOf('('), d.Span.Length);
    }

    [Fact]
    public void CallingAParenthesizedLocal_IsReportedAsNotCallable()
    {
        var d = AssertSingleError("""
            func F() { }
            func Main() {
                let F = 1
                (F)()
            }
            """, DiagnosticDescriptors.Binder.NotCallableValue, 4, 5);
        Assert.Equal("A value of type 'Int' cannot be called", d.Message);
    }

    [Fact]
    public void CallingAnErroneousValue_ReportsOnlyItsOwnError()
    {
        var d = AssertSingleError("""
            func Main() {
                (missing)()
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 2, 6);
        Assert.Equal("The name 'missing' does not exist in the current context", d.Message);
    }

    [Fact]
    public void CallingAValueWithAnErrorInside_ReportsThatError()
    {
        AssertSingleError("""
            func Main() {
                (1 + true)()
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 2, 8);
    }

    [Fact]
    public void CallingANestedParenthesizedFunction_IsNotYetSupported()
    {
        var d = AssertSingleError("""
            func F() { }
            func Main() {
                ((F))()
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 3, 5);
        Assert.Equal("Calling a parenthesized expression is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void CallingALambda_IsNotYetSupported()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = { 1 }()
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 2, 13);
        Assert.Equal("Calling a lambda expression is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void CallingAParenthesizedLambda_IsNotYetSupported()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = ({ 1 })()
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 2, 13);
        Assert.Equal("Calling a parenthesized expression is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void UnsupportedTopLevelDeclaration_IsDescribedInWords()
    {
        var d = AssertSingleError("""
            interface C { }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 1, 1);
        Assert.Equal("A top-level interface declaration is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void UnsupportedTypeSyntax_IsDescribedInWords()
    {
        var d = AssertSingleError("""
            func F(x: Int?) { }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 1, 11);
        Assert.Equal("A nullable type is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void UnsupportedGenericType_IsDescribedInWords()
    {
        var d = AssertSingleError("""
            func F(x: List<Int>) { }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 1, 11);
        Assert.Equal("A generic type is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void UnsupportedNullLiteral_IsDescribedInWords()
    {
        var d = AssertSingleError("""
            func Main() {
                Print(null)
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 2, 11);
        Assert.Equal("The 'null' literal is not yet supported by the compiler", d.Message);
    }

    [Fact]
    public void Print_UnitArgument_ReportsError()
    {
        var d = AssertSingleError("""
            func Greet() {
                Print("hi")
            }
            func Main() {
                Print(Greet())
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 5, 11);
        Assert.Contains("Unit", d.Message, StringComparison.Ordinal);
    }

    // ---- Bug 3: missing return / return type checks ----

    [Fact]
    public void NonUnitFunction_WithoutReturn_ReportsMissingReturn()
    {
        var d = AssertSingleError("""
            func F(): Int {
                Print("x")
            }
            func Main() {
                F()
            }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
        Assert.Contains("'F'", d.Message, StringComparison.Ordinal);
        Assert.Contains("'Int'", d.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NonUnitFunction_EmptyBody_ReportsMissingReturn()
    {
        AssertSingleError("""
            func F(): String {
            }
            func Main() {
                F()
            }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void NonUnitFunction_EndingInReturn_IsValid()
    {
        var (program, _) = Bind("""
            func F(x: Int): Int {
                Print("x")
                return x
            }
            func Main() {
                Print(F(1))
            }
            """);

        Assert.Empty(program.Diagnostics);
        var f = program.Functions.Single(fn => fn.Symbol.Name == "F");
        var statement = Assert.IsType<BoundExpressionStatement>(f.Body.Statements[^1]);
        var ret = Assert.IsType<BoundReturnExpression>(statement.Expression);
        Assert.IsType<BoundParameterExpression>(ret.Value);
    }

    [Fact]
    public void Return_WrongType_ReportsTypeMismatch()
    {
        var d = AssertSingleError("""
            func F(): Int {
                return "s"
            }
            func Main() {
                F()
            }
            """, DiagnosticDescriptors.Binder.TypeMismatch, 2, 12);
        Assert.Contains("'String'", d.Message, StringComparison.Ordinal);
        Assert.Contains("'Int'", d.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BareReturn_InNonUnitFunction_ReportsMissingReturnValue()
    {
        AssertSingleError("""
            func F(): Int {
                return
            }
            func Main() {
                F()
            }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 2, 5);
    }

    [Fact]
    public void ReturnValue_InUnitFunction_ReportsTypeMismatch()
    {
        AssertSingleError("""
            func Main() {
                return 1
            }
            """, DiagnosticDescriptors.Binder.TypeMismatch, 2, 12);
    }

    [Fact]
    public void BareReturn_InUnitFunction_IsValid()
    {
        AssertNoDiagnostics("""
            func Main() {
                Print("x")
                return
            }
            """);
    }

    [Fact]
    public void ExpressionBody_WrongType_ReportsTypeMismatch()
    {
        AssertSingleError("""
            func F(): Int = "s"
            func Main() {
                F()
            }
            """, DiagnosticDescriptors.Binder.TypeMismatch, 1, 17);
    }

    [Fact]
    public void ExpressionBody_MatchingType_IsValid()
    {
        AssertNoDiagnostics("""
            func F(): Int = 1
            func G(s: String): String = s
            func Main() = Print(F())
            """);
    }

    // ---- Bug 4: call checking ----

    [Fact]
    public void Print_TooManyArguments_ReportsArgumentCount()
    {
        var d = AssertSingleError("""
            func Main() {
                Print("a", "b")
            }
            """, DiagnosticDescriptors.Binder.TooManyArguments, 2, 16);
        Assert.Equal("Too many arguments for 'Print': it takes 1", d.Message);
    }

    [Fact]
    public void Print_NoArguments_ReportsMissingArgument()
    {
        var d = AssertSingleError("""
            func Main() {
                Print()
            }
            """, DiagnosticDescriptors.Binder.MissingArgument, 2, 11);
        Assert.Equal("No argument for parameter 'value' of 'Print'", d.Message);
    }

    [Fact]
    public void UserFunction_MissingArgument_ReportsError()
    {
        AssertSingleError("""
            func Greet(name: String) {
                Print(name)
            }
            func Main() {
                Greet()
            }
            """, DiagnosticDescriptors.Binder.MissingArgument, 5, 11);
    }

    [Fact]
    public void UserFunction_WrongArgumentType_ReportsError()
    {
        var d = AssertSingleError("""
            func Greet(name: String, times: Int) {
                Print(name)
            }
            func Main() {
                Greet("a", "b")
            }
            """, DiagnosticDescriptors.Binder.ArgumentTypeMismatch, 5, 16);
        Assert.Contains("'String'", d.Message, StringComparison.Ordinal);
        Assert.Contains("'Int'", d.Message, StringComparison.Ordinal);
    }

    // ---- Bug 5: unsupported callees ----

    [Fact]
    public void MemberCallee_OfAnUnknownName_ReportsTheNameOnly()
    {
        AssertSingleError("""
            func Main() {
                Nope.Call()
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 2, 5);
    }

    [Fact]
    public void TrailingLambda_ReportsUnsupported()
    {
        AssertSingleError("""
            func Greet() {
                Print("x")
            }
            func Main() {
                Greet() { Print("y") }
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 5, 13);
    }

    /// <summary>The delegate gives the local its value, so its uses report nothing more.</summary>
    [Fact]
    public void DelegatedLocal_ReportsUnsupported()
    {
        AssertSingleError("""
            func Main() {
                let x: Int
                    by lazy
                Print(x)
            }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 3, 9);
    }

    [Fact]
    public void UnsupportedStatement_ReportsUnsupported()
    {
        var (program, _) = Bind("""
            func Main() {
                func Inner() { }
            }
            """);
        Assert.Contains(program.Diagnostics, d => d.Descriptor == DiagnosticDescriptors.Binder.UnsupportedConstruct);
    }

    // ---- Bug 6: duplicates ----

    [Fact]
    public void DuplicateFunction_ReportsError()
    {
        AssertSingleError("""
            func Greet() {
                Print("a")
            }
            func Greet() {
                Print("b")
            }
            func Main() {
                Greet()
            }
            """, DiagnosticDescriptors.Binder.DuplicateOverload, 4, 6);
    }

    [Fact]
    public void DuplicateLocal_ReportsError()
    {
        AssertSingleError("""
            func Main() {
                let x = 1
                let x = 2
                Print(x)
            }
            """, DiagnosticDescriptors.Binder.DuplicateSymbol, 3, 9);
    }

    [Fact]
    public void LocalShadowingParameter_ReportsError()
    {
        AssertSingleError("""
            func F(x: Int) {
                let x = 2
            }
            func Main() {
                F(1)
            }
            """, DiagnosticDescriptors.Binder.DuplicateSymbol, 2, 9);
    }

    [Fact]
    public void DuplicateParameter_ReportsError()
    {
        AssertSingleError("""
            func F(x: Int, x: Int) {
            }
            func Main() {
                F(1, 2)
            }
            """, DiagnosticDescriptors.Binder.DuplicateSymbol, 1, 16);
    }

    // ---- Bug 8: integer literal range ----

    [Fact]
    public void IntegerLiteral_Int32MaxValue_IsValid()
    {
        AssertNoDiagnostics("""
            func Main() {
                Print(2147483647)
            }
            """);
    }

    // ---- Bug 9: declared local types ----

    [Fact]
    public void LocalAnnotation_MismatchedInitializer_ReportsTypeMismatch()
    {
        var d = AssertSingleError("""
            func Main() {
                let x: Int = "s"
            }
            """, DiagnosticDescriptors.Binder.TypeMismatch, 2, 18);
        Assert.Contains("'String'", d.Message, StringComparison.Ordinal);
        Assert.Contains("'Int'", d.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LocalAnnotation_MatchingInitializer_UsesDeclaredType()
    {
        var (program, _) = Bind("""
            func Main() {
                let x: Bool = true
                Print(x)
            }
            """);

        Assert.Empty(program.Diagnostics);
        var decl = Assert.IsType<BoundVariableDeclaration>(BinderTestHelper.MainOf(program).Body.Statements[0]);
        Assert.Same(TypeSymbol.Bool, decl.Variable.Type);
    }

    [Fact]
    public void LocalInitializedWithUnit_ReportsNoValue()
    {
        AssertSingleError("""
            func Greet() {
                Print("x")
            }
            func Main() {
                let x = Greet()
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 5, 13);
    }

    [Fact]
    public void LocalWithoutTypeOrInitializer_ReportsError()
    {
        AssertSingleError("""
            func Main() {
                let x
            }
            """, DiagnosticDescriptors.Binder.MissingVariableType, 2, 9);
    }

    // ---- Related: unknown types, missing Main ----

    [Fact]
    public void UnknownParameterType_ReportsUndefinedType()
    {
        var d = AssertSingleError("""
            func F(x: Foo) {
            }
            func Main() {
            }
            """, DiagnosticDescriptors.Binder.UndefinedType, 1, 11);
        Assert.Contains("'Foo'", d.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownLocalType_ReportsUndefinedType()
    {
        AssertSingleError("""
            func Main() {
                let x: Foo = 1
            }
            """, DiagnosticDescriptors.Binder.UndefinedType, 2, 12);
    }

    [Fact]
    public void MissingMain_ReportsError()
    {
        var (program, _) = Bind("""
            func Greet() {
                Print("Hello")
            }
            """);

        var d = Assert.Single(program.Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.MissingMainFunction.Id, d.Descriptor.Id);
    }
}
