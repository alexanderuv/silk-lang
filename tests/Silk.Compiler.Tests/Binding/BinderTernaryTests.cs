using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The ternary <c>condition ? whenTrue : whenFalse</c>: a <c>Bool</c> condition, and a
/// type found from its branches by the same rule as an <c>if</c> expression's.
/// </summary>
public sealed class BinderTernaryTests
{
    private static BoundIfExpression BindTernary(string expression, string declarations = "let c = true")
        => Assert.IsType<BoundIfExpression>(BindLastInitializer($"{declarations}\nlet v = {expression}"));

    [Fact]
    public void BindsToAConditionalWithBothBranches()
    {
        var ternary = BindTernary("c ? 1 : 2");

        Assert.Equal(TypeSymbol.Bool, ternary.Condition.Type);
        Assert.Equal(TypeSymbol.Int, ternary.Type);
        Assert.IsType<BoundLiteralExpression>(ternary.Then);
        Assert.IsType<BoundLiteralExpression>(ternary.Else);
    }

    [Fact]
    public void IntAndLongBranches_WidenToLong()
    {
        var ternary = BindTernary("c ? i : l", "let c = true\nlet i = 1\nlet l = 2L");

        Assert.Equal(TypeSymbol.Long, ternary.Type);
        Assert.IsType<BoundConversionExpression>(ternary.Then);
    }

    [Fact]
    public void LiteralBranch_AdaptsToTheOtherBranch()
    {
        var ternary = BindTernary("c ? b : 1", "let c = true\nlet b: UInt8 = 7");

        Assert.Equal(TypeSymbol.UInt8, ternary.Type);
    }

    [Fact]
    public void LiteralBranches_AdaptToTheDeclaredType()
    {
        AssertNoDiagnostics("""
            func Main() {
                let c = true
                let b: UInt8 = c ? 1 : 200
            }
            """);
    }

    [Theory]
    [InlineData("c ? 1 : \"a\"")]
    [InlineData("if c { 1 } else { \"a\" }")]
    [InlineData("when { c -> 1; else -> \"a\" }")]
    public void ArgumentOfPrint_IsAnAny_WhenItsBranchesHaveNoCommonType(string argument)
        => Assert.Equal(TypeSymbol.Any, ArgumentOfPrint(argument).Type);

    [Theory]
    [InlineData("c ? 1.5f : 2.5")]
    [InlineData("if c { 1.5f } else { 2.5 }")]
    [InlineData("when { c -> 1.5f; else -> 2.5 }")]
    public void ArgumentOfPrint_HasTheCommonTypeOfItsBranches(string argument)
        => Assert.Equal(TypeSymbol.Double, ArgumentOfPrint(argument).Type);

    [Theory]
    [InlineData("c ? (c ? 1.5f : n) : 2.5")]
    [InlineData("c ? 2.5 : (c ? 1.5f : n)")]
    [InlineData("if c { 2.5 } else if c { 1.5f } else { n }")]
    [InlineData("when { c -> 2.5; else -> when { c -> 1.5f; else -> n } }")]
    public void ArgumentOfPrint_IsAnAny_WhenANestedConditionalHasNoCommonType(string argument)
        => Assert.Equal(TypeSymbol.Any, ArgumentOfPrint(argument).Type);

    [Fact]
    public void ArgumentOfPrint_KeepsItsType_WhenItIsNoConditional()
        => Assert.Equal(TypeSymbol.Int, ArgumentOfPrint("1 + 2").Type);

    private static BoundExpression ArgumentOfPrint(string argument)
    {
        var statement = Assert.IsType<BoundExpressionStatement>(BindMainBody($"let c = true\nlet n = 7\nPrint({argument})")[^1]);
        return Assert.Single(Assert.IsType<BoundCallExpression>(statement.Expression).Arguments);
    }

    [Fact]
    public void NestedTernary_BecomesAnObjectAsAValueOfItsOwnType()
    {
        var ternary = BindTernary("c ? x : c ? 1.5f : 2.5", "let c = true\nlet x: Any = 1");

        Assert.Equal(TypeSymbol.Any, ternary.Type);
        var conversion = Assert.IsType<BoundConversionExpression>(ternary.Else);
        Assert.Equal(TypeSymbol.Any, conversion.Type);
        Assert.Equal(TypeSymbol.Double, Assert.IsType<BoundIfExpression>(conversion.Operand).Type);
    }

    [Fact]
    public void NestedTernary_UnifiesEveryBranch()
    {
        var ternary = BindTernary("c ? 1 : !c ? 2L : 3");

        Assert.Equal(TypeSymbol.Long, ternary.Type);
        Assert.Equal(TypeSymbol.Long, Assert.IsType<BoundIfExpression>(ternary.Else).Type);
    }

    [Fact]
    public void NothingBranch_TakesTheOtherBranchsType()
    {
        var program = AssertNoDiagnostics("""
            func F(c: Bool): Int {
                let v = c ? 1 : return -1
                return v
            }
            func Main() { }
            """);
        var declaration = Assert.IsType<BoundVariableDeclaration>(program.Functions[0].Body.Statements[0]);
        Assert.Equal(TypeSymbol.Int, declaration.Variable.Type);
    }

    [Fact]
    public void ExpressionBodiedFunction_InfersTheTernaryType()
    {
        var program = AssertNoDiagnostics("""
            func Abs(x: Int) = x >= 0 ? x : -x
            func Main() { }
            """);
        Assert.Equal(TypeSymbol.Int, program.Functions[0].Symbol.ReturnType);
    }

    [Fact]
    public void RecursiveFunction_WithDeclaredReturnType_Binds()
    {
        AssertNoDiagnostics("""
            func Factorial(n: Int): Int = n <= 1 ? 1 : n * Factorial(n - 1)
            func Main() { }
            """);
    }

    [Fact]
    public void UnitBranches_InStatementPosition_AreAllowed()
    {
        AssertNoDiagnostics("""
            func Main() {
                let c = true
                c ? Print(1) : Print(2)
            }
            """);
    }

    [Fact]
    public void NonBoolCondition_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let v = 1 ? 1 : 2
            }
            """, DiagnosticDescriptors.Binder.ConditionMustBeBool, 2, 13);
        Assert.Equal("A condition must be of type 'Bool', not 'Int'", d.Message);
    }

    [Fact]
    public void IncompatibleBranchTypes_AreAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let v = true ? 1 : "one"
            }
            """, DiagnosticDescriptors.Binder.IncompatibleBranchTypes, 2, 18);
        Assert.Equal("The branches of '? :' have incompatible types 'Int' and 'String'", d.Message);
    }

    [Theory]
    // A branch of a nested conditional that does not convert to the other type.
    [InlineData("b ? (b ? c : i) : d", "? :", "Char", "Double")]
    [InlineData("b ? d : (b ? c : i)", "? :", "Double", "Char")]
    [InlineData("b ? (b ? (b ? i : c) : i) : d", "? :", "Char", "Double")]
    [InlineData("if b { if b { c } else { i } } else { d }", "if", "Char", "Double")]
    [InlineData("if b { d } else if b { c } else { i }", "if", "Double", "Char")]
    [InlineData("when { b -> when { b -> c; else -> i }; else -> d }", "when", "Char", "Double")]
    [InlineData("when { b -> d; else -> { let held = c; b ? held : i } }", "when", "Double", "Char")]
    // Types that convert to each other are not to blame, nested or not.
    [InlineData("when { b -> c; !b -> i; else -> d }", "when", "Char", "Double")]
    [InlineData("when { b -> i; !b -> d; else -> \"a\" }", "when", "Double", "String")]
    [InlineData("when { b -> s; !b -> c; b -> i; else -> \"a\" }", "when", "Int", "String")]
    // A nested conditional is named by its own type when that does not convert.
    [InlineData("b ? (b ? c : i) : \"a\"", "? :", "Int", "String")]
    [InlineData("b ? (when { b -> s; !b -> c; else -> i }) : \"a\"", "? :", "Int", "String")]
    // A literal that adapts to the other type is not to blame.
    [InlineData("b ? (b ? 5 : c) : u", "? :", "Char", "UInt16")]
    [InlineData("b ? u : (b ? 5 : c)", "? :", "UInt16", "Char")]
    [InlineData("when { b -> 5; !b -> u; else -> s }", "when", "UInt16", "Int16")]
    [InlineData("when { b -> 70000; !b -> u; else -> s }", "when", "Int", "UInt16")]
    [InlineData("when { b -> s; !b -> c; b -> 5; else -> \"a\" }", "when", "Int", "String")]
    // A branch without a value is not to blame.
    [InlineData("b ? (b ? return : c) : d", "? :", "Char", "Double")]
    [InlineData("b ? (b ? return : (b ? i : c)) : d", "? :", "Char", "Double")]
    public void IncompatibleBranchTypes_NamesTypesThatDoNotFit(string value, string construct, string first, string second)
    {
        var d = Assert.Single(Analyze($$"""
            func F(b: Bool, c: Char, i: Int, d: Double, s: Int16, u: UInt16) {
                let v = {{value}}
            }
            func Main() { }
            """).Diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.IncompatibleBranchTypes, d.Descriptor);
        Assert.Equal($"The branches of '{construct}' have incompatible types '{first}' and '{second}'", d.Message);
    }

    [Fact]
    public void UnitBranchNextToAValue_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let v = true ? 1 : Print(2)
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 2, 24);
        Assert.Equal("An expression of type 'Unit' does not produce a value", d.Message);
    }

    [Fact]
    public void BranchUsingAnUndefinedName_IsReportedOnce()
    {
        AssertSingleError("""
            func Main() {
                let v = true ? y : 2
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 2, 20);
    }
}
