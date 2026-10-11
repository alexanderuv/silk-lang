using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Semantic checks the binder must perform so that ill-formed programs are
/// rejected at compile time instead of producing unverifiable IL.
/// Each test asserts the diagnostic id and its (1-based) line:column.
/// </summary>
public class BinderDiagnosticTests
{
    private static (BoundProgram Program, SourceText Source) Bind(string source)
    {
        var sourceText = SourceText.From(source);
        var lexer = new Silk.Compiler.Lexer.Lexer(sourceText);
        var parser = new Parser(lexer);
        var compilationUnit = parser.Parse();
        Assert.Empty(parser.Diagnostics);
        var binder = new Binder();
        return (binder.Bind(compilationUnit), sourceText);
    }

    private static Diagnostic AssertSingleError(string source, DiagnosticDescriptor expected, int line, int column)
    {
        var (program, text) = Bind(source);
        var diagnostic = Assert.Single(program.Diagnostics);
        Assert.Equal(expected.Id, diagnostic.Descriptor.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal((line, column), text.GetLineAndColumn(diagnostic.Span.Start));
        return diagnostic;
    }

    private static void AssertNoDiagnostics(string source)
    {
        var (program, _) = Bind(source);
        Assert.Empty(program.Diagnostics);
    }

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

    // ---- Bug 2: Print accepts exactly Int, String and Bool ----

    [Fact]
    public void Print_AcceptsIntStringAndBool()
    {
        AssertNoDiagnostics("""
            func Main() {
                Print(1)
                Print("s")
                Print(true)
                Print(false)
            }
            """);
    }

    [Fact]
    public void BuiltInPrint_DeclaresAcceptedArgumentTypes()
    {
        Assert.Equal(
            new[] { TypeSymbol.Int, TypeSymbol.String, TypeSymbol.Bool },
            BuiltInFunctions.PrintArgumentTypes);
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
            """, BindingDiagnostics.ExpressionHasNoValue, 5, 11);
        Assert.Contains("Unit", d.Message);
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
            """, BindingDiagnostics.MissingReturnValue, 1, 6);
        Assert.Contains("'F'", d.Message);
        Assert.Contains("'Int'", d.Message);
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
            """, BindingDiagnostics.MissingReturnValue, 1, 6);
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
        var ret = Assert.IsType<BoundReturnStatement>(f.Body.Statements[^1]);
        Assert.IsType<BoundParameterExpression>(ret.Expression);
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
            """, BindingDiagnostics.TypeMismatch, 2, 12);
        Assert.Contains("'String'", d.Message);
        Assert.Contains("'Int'", d.Message);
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
            """, BindingDiagnostics.MissingReturnValue, 2, 5);
    }

    [Fact]
    public void ReturnValue_InUnitFunction_ReportsTypeMismatch()
    {
        AssertSingleError("""
            func Main() {
                return 1
            }
            """, BindingDiagnostics.TypeMismatch, 2, 12);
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
            """, BindingDiagnostics.TypeMismatch, 1, 17);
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

    [Fact]
    public void ExpressionBody_WithoutAnnotation_NonUnitValue_RequiresAnnotation()
    {
        var d = AssertSingleError("""
            func F() = 5
            func Main() {
                F()
            }
            """, BindingDiagnostics.ReturnTypeAnnotationRequired, 1, 6);
        Assert.Contains("'F'", d.Message);
    }

    // ---- Bug 4: call checking ----

    [Fact]
    public void Print_TooManyArguments_ReportsArgumentCount()
    {
        var d = AssertSingleError("""
            func Main() {
                Print("a", "b")
            }
            """, BindingDiagnostics.WrongArgumentCount, 2, 5);
        Assert.Contains("'Print'", d.Message);
        Assert.Contains("1", d.Message);
        Assert.Contains("2", d.Message);
    }

    [Fact]
    public void Print_NoArguments_ReportsArgumentCount()
    {
        AssertSingleError("""
            func Main() {
                Print()
            }
            """, BindingDiagnostics.WrongArgumentCount, 2, 5);
    }

    [Fact]
    public void UserFunction_WrongArgumentCount_ReportsError()
    {
        AssertSingleError("""
            func Greet(name: String) {
                Print(name)
            }
            func Main() {
                Greet()
            }
            """, BindingDiagnostics.WrongArgumentCount, 5, 5);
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
            """, BindingDiagnostics.ArgumentTypeMismatch, 5, 16);
        Assert.Contains("'String'", d.Message);
        Assert.Contains("'Int'", d.Message);
    }

    // ---- Bug 5: unsupported callees ----

    [Fact]
    public void MemberAccessCallee_ReportsUnsupported()
    {
        AssertSingleError("""
            func Main() {
                Nope.Call()
            }
            """, BindingDiagnostics.UnsupportedConstruct, 2, 5);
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
            """, BindingDiagnostics.UnsupportedConstruct, 5, 13);
    }

    [Fact]
    public void UnsupportedStatement_ReportsUnsupported()
    {
        var (program, _) = Bind("""
            func Main() {
                while true {
                    Print(1)
                }
            }
            """);
        Assert.True(program.Diagnostics.HasErrors);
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
            """, BindingDiagnostics.DuplicateSymbol, 4, 6);
    }

    [Fact]
    public void FunctionNamedLikeBuiltIn_ReportsDuplicate()
    {
        AssertSingleError("""
            func Print(s: String) {
            }
            func Main() {
                Print("x")
            }
            """, BindingDiagnostics.DuplicateSymbol, 1, 6);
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
            """, BindingDiagnostics.DuplicateSymbol, 3, 9);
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
            """, BindingDiagnostics.DuplicateSymbol, 2, 9);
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
            """, BindingDiagnostics.DuplicateSymbol, 1, 16);
    }

    // ---- Bug 8: integer literal range ----

    [Fact]
    public void IntegerLiteral_OutOfInt32Range_ReportsError()
    {
        var d = AssertSingleError("""
            func Main() {
                Print(3000000000)
            }
            """, BindingDiagnostics.IntegerLiteralOutOfRange, 2, 11);
        Assert.Contains("3000000000", d.Message);
    }

    [Fact]
    public void LongSuffixedLiteral_ReportsNotSupported()
    {
        AssertSingleError("""
            func Main() {
                Print(5L)
            }
            """, BindingDiagnostics.LongLiteralNotSupported, 2, 11);
    }

    [Fact]
    public void IntegerLiteral_Int32MaxValue_IsValid()
    {
        AssertNoDiagnostics("""
            func Main() {
                Print(2147483647)
            }
            """);
    }

    [Fact]
    public void DoubleLiteral_ReportsUnsupported()
    {
        AssertSingleError("""
            func Main() {
                Print(1.5)
            }
            """, BindingDiagnostics.UnsupportedConstruct, 2, 11);
    }

    // ---- Bug 9: declared local types ----

    [Fact]
    public void LocalAnnotation_MismatchedInitializer_ReportsTypeMismatch()
    {
        var d = AssertSingleError("""
            func Main() {
                let x: Int = "s"
            }
            """, BindingDiagnostics.TypeMismatch, 2, 18);
        Assert.Contains("'String'", d.Message);
        Assert.Contains("'Int'", d.Message);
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
        var decl = Assert.IsType<BoundVariableDeclaration>(program.MainFunction!.Body.Statements[0]);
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
            """, BindingDiagnostics.ExpressionHasNoValue, 5, 13);
    }

    [Fact]
    public void LocalWithoutTypeOrInitializer_ReportsError()
    {
        AssertSingleError("""
            func Main() {
                let x
            }
            """, BindingDiagnostics.MissingVariableType, 2, 9);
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
            """, BindingDiagnostics.UndefinedType, 1, 11);
        Assert.Contains("'Foo'", d.Message);
    }

    [Fact]
    public void UnknownLocalType_ReportsUndefinedType()
    {
        AssertSingleError("""
            func Main() {
                let x: Foo = 1
            }
            """, BindingDiagnostics.UndefinedType, 2, 12);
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
        Assert.Equal(BindingDiagnostics.MissingMainFunction.Id, d.Descriptor.Id);
    }
}
