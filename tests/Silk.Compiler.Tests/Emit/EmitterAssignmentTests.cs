namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// Assignment stores into the local; increments leave a value on the stack only
/// when it is used.
/// </summary>
public sealed class EmitterAssignmentTests
{
    [Fact]
    public void Assignment_StoresIntoTheVariablesLocal()
    {
        var stores = Stores(ILReader.MainBody("var x = 1\nx = 5"));

        Assert.Equal(2, stores.Count);
        Assert.Single(stores.Distinct());
    }

    [Fact]
    public void CompoundAssignment_LoadsOperatesAndStores()
    {
        var il = ILReader.MainBody("var x = 1\nx *= 2");
        var store = Assert.Single(Stores(il).Distinct());

        ILReader.AssertInOrder(il, store, LoadOf(store), "mul", store);
    }

    [Fact]
    public void PostfixIncrement_YieldsTheOldValue()
    {
        // The value is copied before one is added to it.
        ILReader.AssertInOrder(ILReader.MainBody("var i = 0\nlet a = i++"), "dup", "add");
    }

    [Fact]
    public void PrefixDecrement_YieldsTheNewValue()
    {
        // The value is copied after one is subtracted from it.
        ILReader.AssertInOrder(ILReader.MainBody("var i = 0\nlet a = --i"), "sub", "dup");
    }

    [Theory]
    [InlineData("i++")]
    [InlineData("++i")]
    public void IncrementStatement_LeavesNothingOnTheStack(string statement)
    {
        var il = ILReader.MainBody($"var i = 0\n{statement}");
        var store = Assert.Single(Stores(il).Distinct());

        ILReader.AssertInOrder(il, store, LoadOf(store), "add", store);
        Assert.DoesNotContain("dup", il);
        Assert.DoesNotContain("pop", il);
    }

    private static List<string> Stores(IEnumerable<string> instructions)
        => [.. instructions.Where(instruction => instruction.StartsWith("stloc", StringComparison.Ordinal))];

    /// <summary>
    /// The instruction that loads the local <paramref name="store"/> stores into.
    /// </summary>
    private static string LoadOf(string store) => "ld" + store[2..];
}
