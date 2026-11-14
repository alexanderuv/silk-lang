namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Assignment stores into the local; increments leave a value on the stack only
/// when it is used.
/// </summary>
public sealed class EmitterAssignmentTests
{
    [Fact]
    public void Assignment_StoresIntoLocal()
    {
        Assert.Equal(
            ["ldc.i4.1", "stloc.0", "ldc.i4.5", "stloc.0"],
            ILReader.MainBody("var x = 1\nx = 5"));
    }

    [Fact]
    public void CompoundAssignment_LoadsOperatesAndStores()
    {
        Assert.Equal(
            ["ldc.i4.1", "stloc.0", "ldloc.0", "ldc.i4.2", "mul", "stloc.0"],
            ILReader.MainBody("var x = 1\nx *= 2"));
    }

    [Fact]
    public void PostfixIncrement_YieldsTheOldValue()
    {
        Assert.Equal(
            ["ldloc.0", "dup", "ldc.i4.1", "add", "stloc.0", "stloc.1"],
            ILReader.MainBody("var i = 0\nlet a = i++").Skip(2));
    }

    [Fact]
    public void PrefixDecrement_YieldsTheNewValue()
    {
        Assert.Equal(
            ["ldloc.0", "ldc.i4.1", "sub", "dup", "stloc.0", "stloc.1"],
            ILReader.MainBody("var i = 0\nlet a = --i").Skip(2));
    }

    [Theory]
    [InlineData("i++")]
    [InlineData("++i")]
    public void IncrementStatement_LeavesNothingOnTheStack(string statement)
    {
        Assert.Equal(
            ["ldloc.0", "ldc.i4.1", "add", "stloc.0"],
            ILReader.MainBody($"var i = 0\n{statement}").Skip(2));
    }
}
