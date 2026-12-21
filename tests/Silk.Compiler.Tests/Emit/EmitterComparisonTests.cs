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

    [Theory]
    [InlineData("Guid", "Guid", "Guid")]
    [InlineData("Version", "Version", "Version")]
    [InlineData("Any", "Any", "Object")]
    [InlineData("IComparable", "String", "IComparable")]
    public void Equality_CallsTheDefaultComparerOfTheWiderType_WithoutBoxing(string left, string right, string compared)
        => Assert.Equal(
            [$"call EqualityComparer<{compared}>::get_Default", "ldarg.0", "ldarg.1", $"callvirt EqualityComparer<{compared}>::Equals", "ret"],
            Body(left, "==", right));

    [Fact]
    public void Inequality_NegatesTheResultOfTheComparer()
        => Assert.Equal(
            ["call EqualityComparer<Guid>::get_Default", "ldarg.0", "ldarg.1", "callvirt EqualityComparer<Guid>::Equals", "ldc.i4.0", "ceq", "ret"],
            Body("Guid", "!=", "Guid"));

    [Fact]
    public void NarrowOperandComparedWithAny_IsBoxedAsItsOwnType()
        => ILReader.AssertContainsRun(Body("UInt8", "==", "Any"), "ldarg.0", "box Byte", "ldarg.1", "callvirt EqualityComparer<Object>::Equals");

    [Theory]
    [InlineData("DayOfWeek", "==", "DayOfWeek")]
    [InlineData("Version", "===", "Version")]
    [InlineData("System.IO.Stream", "===", "IComparable")]
    public void EqualityOfAnEnumOrOfReferences_IsAnInstruction(string left, string op, string right)
        => Assert.Equal(["ldarg.0", "ldarg.1", "ceq", "ret"], Body(left, op, right));

    [Theory]
    [InlineData("DayOfWeek", "==", "bne.un label")]
    [InlineData("DayOfWeek", "!=", "beq label")]
    [InlineData("Version", "===", "bne.un label")]
    [InlineData("Version", "!==", "beq label")]
    public void ConditionOnAnEnumOrReferences_BranchesOnTheComparison(string type, string op, string branch)
    {
        var il = ILReader.Instructions($"func F(a: {type}, b: {type}) {{ if a {op} b {{ Print(1) }} }}\nfunc Main() {{ }}", "F");

        ILReader.AssertContainsRun(il, "ldarg.0", "ldarg.1", branch);
    }

    private static IReadOnlyList<string> Body(string left, string op, string right)
        => ILReader.Instructions($"func F(a: {left}, b: {right}): Bool = a {op} b\nfunc Main() {{ }}", "F");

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
