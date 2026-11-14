using Silk.Compiler.Syntax;
using Xunit;

namespace Silk.Compiler.Tests.Syntax;

/// <summary>
/// Direct unit tests for <see cref="ExpressionContext"/>. The two derived
/// predicates collapse the (condition, bracket-depth) state into the suppression
/// rules that expression parsing actually consults, so they get exhaustive
/// coverage across the four state combinations.
/// </summary>
public sealed class ExpressionContextTests
{
    [Fact]
    public void Default_HasZeroBracketDepth_AndIsNotConditionPosition()
    {
        var ctx = ExpressionContext.Default;

        Assert.Equal(0, ctx.BracketDepth);
        Assert.False(ctx.IsConditionPosition);
    }

    [Fact]
    public void DefaultStruct_EqualsDefaultFactory()
    {
        ExpressionContext zeroInit = default;

        Assert.Equal(ExpressionContext.Default.BracketDepth, zeroInit.BracketDepth);
        Assert.Equal(ExpressionContext.Default.IsConditionPosition, zeroInit.IsConditionPosition);
    }

    [Fact]
    public void AsCondition_FlipsIsConditionPosition_AndPreservesBracketDepth()
    {
        var ctx = ExpressionContext.Default.AsCondition();

        Assert.True(ctx.IsConditionPosition);
        Assert.Equal(0, ctx.BracketDepth);
    }

    [Fact]
    public void AsCondition_DoesNotMutateOriginal()
    {
        var original = ExpressionContext.Default;
        _ = original.AsCondition();

        Assert.False(original.IsConditionPosition);
    }

    [Fact]
    public void AsCondition_PreservesNonZeroBracketDepth()
    {
        var ctx = ExpressionContext.Default.EnteringBrackets().EnteringBrackets().AsCondition();

        Assert.True(ctx.IsConditionPosition);
        Assert.Equal(2, ctx.BracketDepth);
    }

    [Fact]
    public void EnteringBrackets_IncrementsBracketDepth_AndPreservesIsConditionPosition()
    {
        var ctx = ExpressionContext.Default.EnteringBrackets();

        Assert.Equal(1, ctx.BracketDepth);
        Assert.False(ctx.IsConditionPosition);

        var nested = ctx.EnteringBrackets();
        Assert.Equal(2, nested.BracketDepth);
    }

    [Fact]
    public void EnteringBrackets_DoesNotMutateOriginal()
    {
        var original = ExpressionContext.Default;
        _ = original.EnteringBrackets();

        Assert.Equal(0, original.BracketDepth);
    }

    [Fact]
    public void EnteringBrackets_PreservesIsConditionPositionWhenSet()
    {
        var ctx = ExpressionContext.Default.AsCondition().EnteringBrackets();

        Assert.True(ctx.IsConditionPosition);
        Assert.Equal(1, ctx.BracketDepth);
    }

    // IsSoftTerminatorSuppressed: true iff BracketDepth > 0 (regardless of condition position).

    [Fact]
    public void IsSoftTerminatorSuppressed_IsFalse_AtTopLevel()
    {
        var ctx = ExpressionContext.Default;
        Assert.False(ctx.IsSoftTerminatorSuppressed);
    }

    [Fact]
    public void IsSoftTerminatorSuppressed_IsFalse_InTopLevelCondition()
    {
        var ctx = ExpressionContext.Default.AsCondition();
        Assert.False(ctx.IsSoftTerminatorSuppressed);
    }

    [Fact]
    public void IsSoftTerminatorSuppressed_IsTrue_InsideBrackets()
    {
        var ctx = ExpressionContext.Default.EnteringBrackets();
        Assert.True(ctx.IsSoftTerminatorSuppressed);
    }

    [Fact]
    public void IsSoftTerminatorSuppressed_IsTrue_InsideBracketsOfCondition()
    {
        var ctx = ExpressionContext.Default.AsCondition().EnteringBrackets();
        Assert.True(ctx.IsSoftTerminatorSuppressed);
    }

    // IsTrailingLambdaSuppressed: true iff IsConditionPosition && BracketDepth == 0.
    // The previously-buggy case is the (condition, bracketed) combination — it must be FALSE
    // because the enclosing '(' already disambiguates the construct's body.

    [Fact]
    public void IsTrailingLambdaSuppressed_IsFalse_AtTopLevel()
    {
        var ctx = ExpressionContext.Default;
        Assert.False(ctx.IsTrailingLambdaSuppressed);
    }

    [Fact]
    public void IsTrailingLambdaSuppressed_IsTrue_InTopLevelCondition()
    {
        var ctx = ExpressionContext.Default.AsCondition();
        Assert.True(ctx.IsTrailingLambdaSuppressed);
    }

    [Fact]
    public void IsTrailingLambdaSuppressed_IsFalse_InsideBracketsAtTopLevel()
    {
        var ctx = ExpressionContext.Default.EnteringBrackets();
        Assert.False(ctx.IsTrailingLambdaSuppressed);
    }

    [Fact]
    public void IsTrailingLambdaSuppressed_IsFalse_InsideBracketsOfCondition()
    {
        // The previously-buggy case: a trailing lambda inside the parens of a
        // call argument inside a condition expression must NOT be suppressed,
        // because the enclosing '(' already disambiguates the condition body.
        var ctx = ExpressionContext.Default.AsCondition().EnteringBrackets();
        Assert.False(ctx.IsTrailingLambdaSuppressed);
    }
}
