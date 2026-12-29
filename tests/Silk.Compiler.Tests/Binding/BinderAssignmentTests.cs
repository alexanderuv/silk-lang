using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Assignment, compound assignment and increment/decrement of <c>var</c> locals.
/// </summary>
public sealed class BinderAssignmentTests
{
    [Fact]
    public void SimpleAssignment_BindsToAssignmentStatement()
    {
        var statements = BindMainBody("var x = 1\nx = 5");

        var assignment = Assert.IsType<BoundAssignmentStatement>(statements[1]);
        Assert.Equal("x", assignment.Variable.Name);
        Assert.Equal(5, Assert.IsType<BoundLiteralExpression>(assignment.Value).Value.BoxedValue);
    }

    [Theory]
    [InlineData("+=", BoundBinaryOperatorKind.Addition)]
    [InlineData("-=", BoundBinaryOperatorKind.Subtraction)]
    [InlineData("*=", BoundBinaryOperatorKind.Multiplication)]
    [InlineData("/=", BoundBinaryOperatorKind.Division)]
    [InlineData("%=", BoundBinaryOperatorKind.Remainder)]
    public void CompoundAssignment_BindsAsVariableOpValue(string op, Enum expected)
    {
        var statements = BindMainBody($"var x = 1\nx {op} 2");

        var assignment = Assert.IsType<BoundAssignmentStatement>(statements[1]);
        var binary = Assert.IsType<BoundBinaryExpression>(assignment.Value);
        Assert.Equal(expected, binary.Operator.Kind);
        Assert.Same(assignment.Variable, Assert.IsType<BoundVariableExpression>(binary.Left).Variable);
    }

    [Theory]
    [InlineData("++i", BoundUnaryOperatorKind.Increment, true)]
    [InlineData("i++", BoundUnaryOperatorKind.Increment, false)]
    [InlineData("--i", BoundUnaryOperatorKind.Decrement, true)]
    [InlineData("i--", BoundUnaryOperatorKind.Decrement, false)]
    public void IncrementAndDecrement_BindToIncrementExpression(string expression, Enum kind, bool isPrefix)
    {
        var increment = Assert.IsType<BoundIncrementExpression>(BindLastInitializer($"var i = 0\nlet a = {expression}"));

        Assert.Equal(kind, increment.Operator.Kind);
        Assert.Equal(isPrefix, increment.IsPrefix);
        Assert.Same(TypeSymbol.Int, increment.Type);
    }

    [Fact]
    public void IncrementAsStatement_Binds()
    {
        var statements = BindMainBody("var i = 0\ni++");

        var statement = Assert.IsType<BoundExpressionStatement>(statements[1]);
        Assert.IsType<BoundIncrementExpression>(statement.Expression);
    }

    [Fact]
    public void AssigningToLetLocal_ReportsDiagnostic()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = 1
                x = 2
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToLet, 3, 5);
        Assert.Equal("Cannot assign to 'x' because it is declared with 'let'; declare it with 'var' to allow changes", d.Message);
    }

    [Fact]
    public void CompoundAssigningToLetLocal_ReportsDiagnostic()
    {
        AssertSingleError("""
            func Main() {
                let x = 1
                x += 2
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToLet, 3, 5);
    }

    [Fact]
    public void AssigningToParameter_ReportsDiagnostic()
    {
        var d = AssertSingleError("""
            func F(a: Int) {
                a = 2
            }
            func Main() {
                F(1)
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToParameter, 2, 5);
        Assert.Equal("Cannot assign to 'a' because it is a parameter; copy it into a 'var' first", d.Message);
    }

    [Fact]
    public void AssigningWrongTypeToVar_ReportsTypeMismatchAtValue()
    {
        var d = AssertSingleError("""
            func Main() {
                var x = 1
                x = "s"
            }
            """, DiagnosticDescriptors.Binder.TypeMismatch, 3, 9);
        Assert.Equal("Cannot convert type 'String' to 'Int'", d.Message);
    }

    [Fact]
    public void CompoundAssignmentWithUndefinedOperator_ReportsUndefinedOperator()
    {
        var d = AssertSingleError("""
            func Main() {
                var b = true
                b += 1
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 3, 7);
        Assert.Equal("Operator '+=' cannot be applied to operands of type 'Bool' and 'Int'", d.Message);
    }

    [Fact]
    public void IncrementingBool_ReportsUndefinedUnaryOperator()
    {
        var d = AssertSingleError("""
            func Main() {
                var b = true
                b++
            }
            """, DiagnosticDescriptors.Binder.UndefinedUnaryOperator, 3, 6);
        Assert.Equal("Operator '++' cannot be applied to an operand of type 'Bool'", d.Message);
    }

    [Fact]
    public void IncrementingLetLocal_ReportsDiagnostic()
    {
        AssertSingleError("""
            func Main() {
                let i = 0
                ++i
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToLet, 3, 7);
    }

    [Fact]
    public void IncrementingParameter_ReportsDiagnostic()
    {
        AssertSingleError("""
            func F(a: Int) {
                a--
            }
            func Main() {
                F(1)
            }
            """, DiagnosticDescriptors.Binder.CannotAssignToParameter, 2, 5);
    }

    [Fact]
    public void AssigningToNonVariable_ReportsInvalidTarget()
    {
        var d = AssertSingleError("""
            func Five(): Int = 5
            func Main() {
                Five() = 2
            }
            """, DiagnosticDescriptors.Binder.InvalidAssignmentTarget, 3, 5);
        Assert.Equal("Only a variable, field, property, subscript or array element can be assigned, incremented or decremented", d.Message);
    }

    [Fact]
    public void IncrementingLiteral_ReportsInvalidTarget()
    {
        AssertSingleError("""
            func Main() {
                let x = 5++
            }
            """, DiagnosticDescriptors.Binder.InvalidAssignmentTarget, 2, 13);
    }

    /// <summary>
    /// The type that the value is assigned to is not known, so its branches need no common type.
    /// </summary>
    [Theory]
    [InlineData("page.Main = c ? Rect() : Circle()")]
    [InlineData("page.Main = if c { Rect() } else { Circle() }")]
    [InlineData("page.Main = when { c -> Rect(); else -> Circle() }")]
    [InlineData("page.Titel = c ? 1 : \"a\"", "SILK2065 6:6: The type 'Page' has no member named 'Titel'")]
    [InlineData("titel = c ? 1 : \"a\"", "SILK2001 6:1: The name 'titel' does not exist in the current context")]
    [InlineData("titel[0] = c ? 1 : \"a\"", "SILK2001 6:1: The name 'titel' does not exist in the current context")]
    public void ConditionalAssignedToAnUnknownType_NeedsNoCommonType(string assignment, params string[] errors)
        => AssertErrors(
            $$"""
            interface Shape
            class Rect : Shape
            class Circle : Shape
            class Page { var Main: Shap = Rect() }
            func Draw(page: Page, c: Bool) {
            {{assignment}}
            }
            func Main() { }
            """,
            ["SILK2014 4:24: The type 'Shap' could not be found\n4:24: Did you mean 'Shape'?", .. errors]);

    [Fact]
    public void ValueAssignedToAnUnknownName_StillReportsItsOwnErrors()
        => AssertErrors(
            "func Main() { titel = true ? count : \"a\" }",
            "SILK2001 1:15: The name 'titel' does not exist in the current context",
            "SILK2001 1:30: The name 'count' does not exist in the current context");
}
