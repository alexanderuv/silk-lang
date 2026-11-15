namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Comparison, equality and logical operators. <c>&amp;&amp;</c> and <c>||</c>
/// branch so the right operand is evaluated only when needed.
/// </summary>
public sealed class EmitterComparisonTests
{
    [Theory]
    [InlineData("<", "clt")]
    [InlineData(">", "cgt")]
    [InlineData("<=", "cgt")]
    [InlineData(">=", "clt")]
    [InlineData("==", "ceq")]
    [InlineData("!=", "ceq")]
    public void IntComparison_ComputesItsValueWithoutBranching(string op, string compare)
    {
        var il = ILReader.Instructions($"func F(a: Int, b: Int): Bool = a {op} b\nfunc Main() {{ }}", "F");

        Assert.Contains(compare, il);
        Assert.DoesNotContain(il, ILReader.IsBranch);
    }

    [Theory]
    [InlineData("==", "call String::op_Equality")]
    [InlineData("!=", "call String::op_Inequality")]
    public void StringEquality_CallsValueEqualityOperator(string op, string call)
    {
        Assert.Contains(call, ILReader.MainBody($"let c = \"a\" {op} \"b\""));
    }

    [Fact]
    public void LogicalNot_ComparesWithFalse()
    {
        var il = ILReader.MainBody("let c = !true");

        Assert.Contains("ceq", il);
        Assert.DoesNotContain(il, ILReader.IsBranch);
    }

    [Fact]
    public void LogicalAnd_SkipsRightOperandWhenLeftIsFalse()
    {
        var il = ILReader.Instructions("func F(a: Bool, b: Bool): Bool = a && b\nfunc Main() { }", "F");

        ILReader.AssertInOrder(il, "ldarg.0", "brfalse label", "ldarg.1");
    }

    [Fact]
    public void LogicalOr_SkipsRightOperandWhenLeftIsTrue()
    {
        var il = ILReader.Instructions("func F(a: Bool, b: Bool): Bool = a || b\nfunc Main() { }", "F");

        ILReader.AssertInOrder(il, "ldarg.0", "brtrue label", "ldarg.1");
    }
}
