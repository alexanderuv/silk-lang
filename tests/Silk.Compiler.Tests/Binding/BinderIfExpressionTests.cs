using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <c>if</c> used as an expression: block values, branch-type unification, and
/// the diagnostics for branches that can't produce a common value.
/// </summary>
public sealed class BinderIfExpressionTests
{
    private static BoundIfExpression BindIf(string expression, string declarations = "let c = true")
        => Assert.IsType<BoundIfExpression>(BindLastInitializer($"{declarations}\nlet v = {expression}"));

    [Fact]
    public void BranchesOfTheSameType_GiveThatType()
    {
        var ifExpression = BindIf("if c { 1 } else { 2 }");
        Assert.Equal(TypeSymbol.Int, ifExpression.Type);
        Assert.Equal(TypeSymbol.Int, ifExpression.Then.Type);
        Assert.NotNull(ifExpression.Else);
        Assert.Equal(TypeSymbol.Int, ifExpression.Else.Type);
    }

    [Fact]
    public void BlockValue_IsItsTrailingExpression()
    {
        var ifExpression = BindIf("""
            if c {
                    let x = 1
                    x + 1
                } else { 0 }
            """);
        var then = Assert.IsType<BoundBlockExpression>(ifExpression.Then);
        Assert.Single(then.Statements);
        Assert.IsType<BoundBinaryExpression>(then.Value);
    }

    [Fact]
    public void IntAndLongBranches_WidenToLong()
    {
        var ifExpression = BindIf("if c { i } else { l }", "let c = true\nlet i = 1\nlet l = 2L");
        Assert.Equal(TypeSymbol.Long, ifExpression.Type);
        var then = Assert.IsType<BoundBlockExpression>(ifExpression.Then);
        Assert.IsType<BoundConversionExpression>(then.Value);
    }

    [Fact]
    public void LiteralBranch_AdaptsToTheOtherBranch()
    {
        var ifExpression = BindIf("if c { b } else { 1 }", "let c = true\nlet b: UInt8 = 7");
        Assert.Equal(TypeSymbol.UInt8, ifExpression.Type);
    }

    [Fact]
    public void LiteralBranches_AdaptToTheDeclaredType()
    {
        AssertNoDiagnostics("""
            func Main() {
                let c = true
                let b: UInt8 = if c { 1 } else { 200 }
            }
            """);
    }

    [Theory]
    [InlineData("Long")]
    [InlineData("UInt8")]
    public void LiteralBranches_AreBoundAsTheExpectedType(string typeName)
    {
        var ifExpression = Assert.IsType<BoundIfExpression>(BindLastInitializer($"let c = true\nlet v: {typeName} = if c {{ 1 }} else {{ 2 }}"));
        Assert.Equal(typeName, ifExpression.Type.Name);
        Assert.Equal(typeName, LiteralValueOf(ifExpression.Then).Type.Name);
        Assert.Equal(typeName, LiteralValueOf(ifExpression.Else).Type.Name);
    }

    [Fact]
    public void IfStatement_WithMismatchedBranchTypes_IsNotAnError()
    {
        AssertNoDiagnostics("""
            func Main() {
                let c = true
                if c { 1 } else { "one" }
            }
            """);
    }

    [Fact]
    public void ElseIfOfLiterals_AdaptsToAnEarlierBranch()
    {
        var ifExpression = BindIf("if c { b } else if !c { 1 } else { 2 }", "let c = true\nlet b: UInt8 = 7");
        Assert.Equal(TypeSymbol.UInt8, ifExpression.Type);
        var elseIf = Assert.IsType<BoundIfExpression>(ifExpression.Else);
        Assert.Equal(TypeSymbol.UInt8, elseIf.Type);
        Assert.Equal(TypeSymbol.UInt8, LiteralValueOf(elseIf.Then).Type);
        Assert.Equal(TypeSymbol.UInt8, LiteralValueOf(elseIf.Else).Type);
    }

    [Fact]
    public void NestedConditionalOfLiterals_AdaptsToALaterBranch()
    {
        // Int16 converts to Int, but the literals settle on Int16 rather than widen b.
        var ifExpression = BindIf("if c { if !c { 1 } else { 2 } } else { b }", "let c = true\nlet b: Int16 = 7");
        Assert.Equal(TypeSymbol.Int16, ifExpression.Type);
        var inner = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundBlockExpression>(ifExpression.Then).Value);
        Assert.Equal(TypeSymbol.Int16, LiteralValueOf(inner.Then).Type);
    }

    [Fact]
    public void LiteralsNothingSettles_DefaultToInt()
    {
        var ifExpression = BindIf("if c { if !c { 1 } else { 2 } } else { 3 }");
        Assert.Equal(TypeSymbol.Int, ifExpression.Type);
        var inner = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundBlockExpression>(ifExpression.Then).Value);
        Assert.Equal(TypeSymbol.Int, LiteralValueOf(inner.Then).Type);
    }

    [Fact]
    public void ElseIfWithALiteralTooLargeForTheEarlierBranch_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let c = true
                let b: UInt8 = 7
                let v = if c { b } else if !c { 1 } else { 300 }
            }
            """, DiagnosticDescriptors.Binder.IncompatibleBranchTypes, 4, 13);
        Assert.Equal("The branches of 'if' have incompatible types 'UInt8' and 'Int'", d.Message);
    }

    [Fact]
    public void BranchesWithoutACommonType_TakeAnExpectedTypeBothConvertTo()
    {
        var ifExpression = Assert.IsType<BoundIfExpression>(BindLastInitializer("""
            let c = true
            let a: Int16 = 1
            let b: UInt16 = 2
            let v: Double = if c { a } else { b }
            """));
        Assert.Equal(TypeSymbol.Double, ifExpression.Type);
        Assert.IsType<BoundConversionExpression>(Assert.IsType<BoundBlockExpression>(ifExpression.Then).Value);
        Assert.IsType<BoundConversionExpression>(Assert.IsType<BoundBlockExpression>(ifExpression.Else).Value);
    }

    [Theory]
    [InlineData("func Main() {\n    var v: Double = 0.0\n    v = if c() { a() } else { b() }\n}")]
    [InlineData("func F(): Double {\n    return if c() { a() } else { b() }\n}\nfunc Main() { }")]
    [InlineData("func F(): Double = if c() { a() } else { b() }\nfunc Main() { }")]
    [InlineData("func F(v: Double = if c() { a() } else { b() }) { }\nfunc Main() { }")]
    [InlineData("func Show(v: Double) { }\nfunc Main() {\n    Show(if c() { a() } else { b() })\n}")]
    [InlineData("func Main() {\n    let v: Double = when { c() -> a(); else -> b() }\n}")]
    [InlineData("func Main() {\n    let v: Double = c() ? a() : b()\n}")]
    public void BranchesWithoutACommonType_TakeTheExpectedTypeOfEveryUse(string program)
    {
        // Int16 and UInt16 have no common type, but both convert to Double.
        AssertNoDiagnostics($$"""
            func c(): Bool = true
            func a(): Int16 = 1
            func b(): UInt16 = 2
            {{program}}
            """);
    }

    [Theory]
    [InlineData("let y: Double = if c { if c { a } else { b } } else { \"s\" }", 59)]
    [InlineData("let y: Double = if c { \"s\" } else { a }", 28)]
    [InlineData("let y: Double = when { c -> a; else -> \"s\" }", 44)]
    [InlineData("let y: Double = c ? a : \"s\"", 29)]
    [InlineData("var y: Double = 0.0\n    y = if c { a } else { \"s\" }", 27)]
    public void BranchThatDoesNotConvertToTheExpectedType_IsReportedAtThatBranch(string statement, int column)
    {
        // No branch has type Double on its own, so only the expected type can unify them.
        var line = 5 + statement.Count(static ch => ch == '\n');
        var d = AssertSingleError($$"""
            func Main() {
                let c = true
                let a: Int16 = 1
                let b: UInt16 = 2
                {{statement}}
            }
            """, DiagnosticDescriptors.Binder.TypeMismatch, line, column);
        Assert.Equal("Cannot convert type 'String' to 'Double'", d.Message);
    }

    [Theory]
    [InlineData("func F(): Double {\n    return if c() { a() } else { \"s\" }\n}", 2, 34)]
    [InlineData("func F(): Double = if c() { a() } else { \"s\" }", 1, 42)]
    [InlineData("func Show(v: Double) { }\nfunc F() {\n    Show(if c() { a() } else { \"s\" })\n}", 3, 32)]
    public void BranchThatDoesNotConvertToTheTypeOfAReturnOrParameter_IsReportedAtThatBranch(string function, int line, int column)
    {
        var d = AssertSingleError($$"""
            {{function}}
            func c(): Bool = true
            func a(): Int16 = 1
            func Main() { }
            """, DiagnosticDescriptors.Binder.TypeMismatch, line, column);
        Assert.Equal("Cannot convert type 'String' to 'Double'", d.Message);
    }

    [Fact]
    public void BranchThatNeedsAnExplicitConversionToTheExpectedType_IsReportedAtThatBranch()
    {
        var d = AssertSingleError("""
            func Main() {
                let c = true
                let x: Int = if c { 1 } else { 2L }
            }
            """, DiagnosticDescriptors.Binder.ExplicitConversionRequired, 3, 36);
        Assert.Equal("Cannot implicitly convert type 'Long' to 'Int' because the conversion could lose data; use 'ToInt()' to convert it", d.Message);
    }

    [Fact]
    public void BranchOfADefaultValueThatDoesNotConvertToTheParameterType_IsReportedAtThatBranch()
    {
        var d = AssertSingleError("""
            func F(v: Double = if c() { a() } else { "s" }) { }
            func c(): Bool = true
            func a(): Int16 = 1
            func Main() { }
            """, DiagnosticDescriptors.Binder.TypeMismatch, 1, 42);
        Assert.Equal("Cannot convert type 'String' to 'Double'", d.Message);
    }

    [Fact]
    public void NestedWhenOfLiterals_AdaptsToAnEarlierBranch()
    {
        var ifExpression = BindIf("if c { b } else { when { c -> 1; else -> 2 } }", "let c = true\nlet b: UInt8 = 7");
        Assert.Equal(TypeSymbol.UInt8, ifExpression.Type);
        var when = Assert.IsType<BoundWhenExpression>(Assert.IsType<BoundBlockExpression>(ifExpression.Else).Value);
        Assert.Equal(TypeSymbol.UInt8, Assert.IsType<BoundLiteralExpression>(when.Entries[0].Body).Type);
    }

    /// <summary>
    /// Gets the literal a branch block ends in.
    /// </summary>
    private static BoundLiteralExpression LiteralValueOf(BoundExpression? branch)
        => Assert.IsType<BoundLiteralExpression>(Assert.IsType<BoundBlockExpression>(branch).Value);

    [Fact]
    public void NothingBranch_TakesTheOtherBranchsType()
    {
        var program = AssertNoDiagnostics("""
            func F(c: Bool): Int {
                let v = if c { 1 } else { return -1 }
                return v
            }
            func Main() { }
            """);
        var declaration = Assert.IsType<BoundVariableDeclaration>(program.Functions[0].Statements[0]);
        Assert.Equal(TypeSymbol.Int, declaration.Variable.Type);
    }

    [Fact]
    public void ElseIfChain_UnifiesEveryBranch()
    {
        var ifExpression = BindIf("if c { 1 } else if !c { 2L } else { 3 }");
        Assert.Equal(TypeSymbol.Long, ifExpression.Type);
        Assert.Equal(TypeSymbol.Long, Assert.IsType<BoundIfExpression>(ifExpression.Else).Type);
    }

    [Fact]
    public void ExpressionBodiedFunction_InfersTheIfType()
    {
        var program = AssertNoDiagnostics("""
            func Abs(x: Int) = if x >= 0 { x } else { -x }
            func Main() { }
            """);
        Assert.Equal(TypeSymbol.Int, program.Functions[0].Symbol.ReturnType);
    }

    [Fact]
    public void IfWithoutElse_OfUnitBranch_IsAUnitExpression()
    {
        var program = AssertNoDiagnostics("""
            func Log(x: Int) = if x > 0 { Print(x) }
            func Main() { }
            """);
        Assert.Equal(TypeSymbol.Unit, program.Functions[0].Symbol.ReturnType);
    }

    [Fact]
    public void IfWithoutElse_UsedAsAValue_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let v = if true { 1 }
            }
            """, DiagnosticDescriptors.Binder.IfExpressionMissingElse, 2, 13);
        Assert.Equal("'if' must have an 'else' branch when its value is used", d.Message);
    }

    [Fact]
    public void ParenthesizedIfWithoutElse_InAStatement_IsUsedAsAValue()
    {
        AssertSingleError("""
            func Main() {
                (if true { 1 })
            }
            """, DiagnosticDescriptors.Binder.IfExpressionMissingElse, 2, 6);
    }

    [Fact]
    public void IncompatibleBranchTypes_AreAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let v = if true { 1 } else { "one" }
            }
            """, DiagnosticDescriptors.Binder.IncompatibleBranchTypes, 2, 13);
        Assert.Equal("The branches of 'if' have incompatible types 'Int' and 'String'", d.Message);
    }

    [Fact]
    public void SignedAndUnsignedBranches_AreIncompatible()
    {
        AssertSingleError("""
            func Main() {
                let a: UInt32 = 1
                let b: Int = 2
                let v = if true { a } else { b }
            }
            """, DiagnosticDescriptors.Binder.IncompatibleBranchTypes, 4, 13);
    }

    [Fact]
    public void UnitBranchNextToAValue_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let v = if true { 1 } else { Print(2) }
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 2, 34);
        Assert.Equal("An expression of type 'Unit' does not produce a value", d.Message);
    }

    [Theory]
    [InlineData("let y = 1")]
    [InlineData("n = 1")]
    [InlineData("for i in 1...2 { }")]
    [InlineData("")]
    public void BranchThatDoesNotEndInAnExpression_HasNoValue(string statement)
    {
        AssertSingleError($$"""
            func Main() {
                var n = 0
                let v = if true { {{statement}} } else { 2 }
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 3, 21);
    }

    [Fact]
    public void AllUnitBranches_UsedAsAValue_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let v = if true { Print(1) } else { Print(2) }
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 2, 13);
    }

    [Fact]
    public void NonBoolCondition_IsAnError()
    {
        AssertSingleError("""
            func Main() {
                let v = if 1 { 1 } else { 2 }
            }
            """, DiagnosticDescriptors.Binder.ConditionMustBeBool, 2, 16);
    }

    [Fact]
    public void BranchLocals_AreScopedToTheirBranch()
    {
        AssertSingleError("""
            func Main() {
                let v = if true { let y = 1
                    y } else { y }
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 3, 20);
    }

    [Fact]
    public void FlowAnalysis_ReturningBranchDoesNotFallThrough()
    {
        // x is only assigned on the branch that continues.
        AssertNoDiagnostics("""
            func F(c: Bool): Int {
                var x: Int
                let v = if c { x = 1
                    x } else { return 0 }
                return x + v
            }
            func Main() { }
            """);
    }

    [Fact]
    public void IfStatementBehavior_IsUnchanged()
    {
        // In statement position the branch values are discarded, so they need not unify.
        AssertNoDiagnostics("""
            func Main() {
                if true { 1 } else { "one" }
            }
            """);
    }
}
