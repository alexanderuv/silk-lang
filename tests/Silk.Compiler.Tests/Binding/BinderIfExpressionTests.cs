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
        var declaration = Assert.IsType<BoundVariableDeclaration>(program.Functions[0].Body.Statements[0]);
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

    [Fact]
    public void BranchEndingInADeclaration_HasNoValue()
    {
        AssertSingleError("""
            func Main() {
                let v = if true { let y = 1 } else { 2 }
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 2, 21);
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
