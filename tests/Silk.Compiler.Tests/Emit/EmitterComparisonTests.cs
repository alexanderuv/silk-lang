namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Comparison, equality and logical operators. <c>&amp;&amp;</c> and <c>||</c>
/// branch so the right operand is evaluated only when needed.
/// </summary>
public class EmitterComparisonTests
{
    private static IReadOnlyList<string> Compare(string op)
        // Locals: 0 = a, 1 = b, 2 = result. Strip the shared prologue and epilogue.
        => ILReader.MainBody($"let a = 1\nlet b = 2\nlet c = a {op} b").Skip(4).SkipLast(1).ToList();

    [Theory]
    [InlineData("<", new[] { "ldloc.0", "ldloc.1", "clt" })]
    [InlineData(">", new[] { "ldloc.0", "ldloc.1", "cgt" })]
    [InlineData("<=", new[] { "ldloc.0", "ldloc.1", "cgt", "ldc.i4.0", "ceq" })]
    [InlineData(">=", new[] { "ldloc.0", "ldloc.1", "clt", "ldc.i4.0", "ceq" })]
    [InlineData("==", new[] { "ldloc.0", "ldloc.1", "ceq" })]
    [InlineData("!=", new[] { "ldloc.0", "ldloc.1", "ceq", "ldc.i4.0", "ceq" })]
    public void IntComparison_EmitsCompareOpcodes(string op, string[] expected)
    {
        Assert.Equal(expected, Compare(op));
    }

    [Theory]
    [InlineData("==", "call String::op_Equality")]
    [InlineData("!=", "call String::op_Inequality")]
    public void StringEquality_CallsValueEqualityOperator(string op, string call)
    {
        Assert.Equal(
            new[] { "ldstr \"a\"", "ldstr \"b\"", call, "stloc.0" },
            ILReader.MainBody($"let c = \"a\" {op} \"b\""));
    }

    [Fact]
    public void LogicalNot_ComparesWithFalse()
    {
        Assert.Equal(
            new[] { "ldc.i4.1", "ldc.i4.0", "ceq", "stloc.0" },
            ILReader.MainBody("let c = !true"));
    }

    [Fact]
    public void LogicalAnd_SkipsRightOperandWhenLeftIsFalse()
    {
        Assert.Equal(
            new[] { "ldloc.0", "brfalse label", "ldloc.1", "br label", "ldc.i4.0", "stloc.2" },
            ILReader.MainBody("let a = true\nlet b = false\nlet c = a && b").Skip(4));
    }

    [Fact]
    public void LogicalOr_SkipsRightOperandWhenLeftIsTrue()
    {
        Assert.Equal(
            new[] { "ldloc.0", "brtrue label", "ldloc.1", "br label", "ldc.i4.1", "stloc.2" },
            ILReader.MainBody("let a = true\nlet b = false\nlet c = a || b").Skip(4));
    }
}
