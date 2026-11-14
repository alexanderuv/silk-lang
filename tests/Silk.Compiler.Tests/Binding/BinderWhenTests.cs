using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <c>when</c> without a subject, as a statement and as an expression.
/// </summary>
public class BinderWhenTests
{
    [Fact]
    public void WhenStatement_LowersToAnIfChain()
    {
        var body = BindMainBody("""
            let x = 3
            when {
                x < 0 -> Print("negative")
                x == 0 -> Print("zero")
                else -> Print("positive")
            }
            """);
        var first = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundExpressionStatement>(body[1]).Expression);
        var second = Assert.IsType<BoundIfExpression>(first.Else);
        Assert.IsType<BoundBlockExpression>(second.Else);
        Assert.Equal(TypeSymbol.Unit, first.Type);
    }

    [Fact]
    public void WhenStatement_ElseIsOptional()
    {
        AssertNoDiagnostics("""
            func Main() {
                let x = 3
                when {
                    x > 2 -> Print("big")
                }
            }
            """);
    }

    [Fact]
    public void SeveralConditions_AreJoinedWithOr()
    {
        var body = BindMainBody("""
            let x = 3
            when {
                x == 1, x == 3 -> Print("odd")
            }
            """);
        var ifExpression = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundExpressionStatement>(body[1]).Expression);
        var condition = Assert.IsType<BoundBinaryExpression>(ifExpression.Condition);
        Assert.Equal(BoundBinaryOperatorKind.LogicalOr, condition.Operator.Kind);
    }

    [Fact]
    public void WhenExpression_UnifiesItsBodies()
    {
        var when = BindLastInitializer("""
            let x = 3
            let v = when {
                x < 0 -> 1
                x == 0 -> 2L
                else -> 3
            }
            """);
        Assert.Equal(TypeSymbol.Long, when.Type);
    }

    [Fact]
    public void WhenExpression_BlockBody_IsItsTrailingValue()
    {
        var when = BindLastInitializer("""
            let x = 3
            let v = when {
                x > 0 -> {
                    let y = x * 2
                    y + 1
                }
                else -> 0
            }
            """);
        Assert.Equal(TypeSymbol.Int, when.Type);
    }

    [Fact]
    public void WhenExpression_NothingBody_FitsTheOtherBodies()
    {
        AssertNoDiagnostics("""
            func F(x: Int): Int {
                let v = when {
                    x > 0 -> x
                    else -> return 0
                }
                return v
            }
            func Main() { }
            """);
    }

    [Fact]
    public void ExpressionBodiedFunction_InfersTheWhenType()
    {
        var program = AssertNoDiagnostics("""
            func Sign(x: Int) = when {
                x < 0 -> -1
                x == 0 -> 0
                else -> 1
            }
            func Main() { }
            """);
        Assert.Equal(TypeSymbol.Int, program.Functions[0].Symbol.ReturnType);
    }

    [Fact]
    public void NonBoolCondition_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                when {
                    1 -> Print("one")
                }
            }
            """, DiagnosticDescriptors.Binder.ConditionMustBeBool, 3, 9);
        Assert.Equal("A condition must be of type 'Bool', not 'Int'", d.Message);
    }

    [Fact]
    public void WhenExpressionWithoutElse_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = 3
                let v = when {
                    x > 0 -> "positive"
                }
            }
            """, DiagnosticDescriptors.Binder.WhenExpressionMissingElse, 3, 13);
        Assert.Equal("'when' must have an 'else' branch when its value is used, unless its entries cover every value", d.Message);
    }

    [Fact]
    public void WhenExpressionWithoutElse_IsAnErrorEvenWithUnitBodies()
    {
        AssertSingleError("""
            func Log(x: Int) = when {
                x > 0 -> Print(x)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.WhenExpressionMissingElse, 1, 20);
    }

    [Fact]
    public void IncompatibleBodies_AreAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = 3
                let v = when {
                    x > 0 -> 1
                    else -> "none"
                }
            }
            """, DiagnosticDescriptors.Binder.IncompatibleBranchTypes, 3, 13);
        Assert.Equal("The branches of 'when' have incompatible types 'Int' and 'String'", d.Message);
    }

    [Fact]
    public void ElseThatIsNotLast_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                let x = 3
                when {
                    else -> Print("other")
                    x > 0 -> Print("positive")
                }
            }
            """, DiagnosticDescriptors.Binder.WhenElseNotLast, 4, 9);
        Assert.Equal("'else' must be the last entry of 'when'", d.Message);
    }

    [Fact]
    public void InConditionWithoutSubject_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                when {
                    in 1...3 -> Print("small")
                }
            }
            """, DiagnosticDescriptors.Binder.WhenConditionNeedsSubject, 3, 9);
        Assert.Equal("An 'in' condition needs a 'when' subject to test", d.Message);
    }

    [Fact]
    public void WhenStatementWithElseWhereEveryBodyReturns_SatisfiesTheReturnType()
    {
        AssertNoDiagnostics("""
            func F(x: Int): Int {
                when {
                    x < 0 -> return -1
                    x == 0 -> { return 0 }
                    else -> return 1
                }
            }
            func Main() { }
            """);
    }

    [Fact]
    public void WhenStatementWithoutElse_CanFallThrough()
    {
        AssertSingleError("""
            func F(x: Int): Int {
                when {
                    x < 0 -> return -1
                }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.MissingReturnValue, 1, 6);
    }

    [Fact]
    public void AssignmentInEveryEntryAndElse_IsDefinite()
    {
        AssertNoDiagnostics("""
            func F(x: Int) {
                let label: String
                when {
                    x < 0 -> { label = "negative" }
                    x == 0 -> { label = "zero" }
                    else -> { label = "positive" }
                }
                Print(label)
            }
            func Main() { }
            """);
    }

    [Fact]
    public void AssignmentMissingFromOneEntry_IsNotDefinite()
    {
        AssertSingleError("""
            func F(x: Int) {
                let label: String
                when {
                    x < 0 -> { label = "negative" }
                    x == 0 -> Print("zero")
                    else -> { label = "positive" }
                }
                Print(label)
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnassignedVariable, 8, 11);
    }
}
