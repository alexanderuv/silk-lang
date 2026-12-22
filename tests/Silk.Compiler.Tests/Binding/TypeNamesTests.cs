using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Testing;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The names that a message gives to types which share a simple name.
/// </summary>
public sealed class TypeNamesTests
{
    private static readonly CoreTypes Core = TestReferences.LoadCore(TestReferences.WithLibrary);

    private static MetadataTypeSymbol Find(string @namespace, string name)
    {
        var type = Core.References.FindType(@namespace, name);
        Assert.NotNull(type);
        return type;
    }

    [Fact]
    public void TypesWithTheirOwnNames_HaveSimpleOnes()
        => Assert.Equal(("Item", "Version"), TypeNames.Of(Find("Lib", "Item"), Find("System", "Version")));

    [Fact]
    public void OneTypeTwice_HasItsSimpleName()
        => Assert.Equal(("Item", "Item"), TypeNames.Of(Find("Lib", "Item"), Find("Lib", "Item")));

    [Fact]
    public void DifferentTypesOfOneName_HaveTheirNamespaces()
        => Assert.Equal(("Lib.Item", "Other.Item"), TypeNames.Of(Find("Lib", "Item"), Find("Other", "Item")));

    [Fact]
    public void BuiltInType_HasTheNameOfItsDotNetType()
        => Assert.Equal(("System.Int32", "Lib.Int"), TypeNames.Of(TypeSymbol.Int, Find("Lib", "Int")));

    [Fact]
    public void Unit_HasTheNameOfItsDotNetType()
    {
        var unit = Assert.Single(BinderTestHelper.AssertNoDiagnostics("struct Unit\nfunc Main() { }").Structs);

        Assert.Equal(("System.Void", "Unit"), TypeNames.Of(TypeSymbol.Unit, unit));
        Assert.Equal(("Unit", "Int"), TypeNames.Of(TypeSymbol.Unit, TypeSymbol.Int));
    }

    [Fact]
    public void StructOfTheProgram_HasTheNamespaceOfTheFile()
    {
        var item = Assert.Single(BinderTestHelper.AssertNoDiagnostics("namespace A.B\nstruct Item\nfunc Main() { }").Structs);

        Assert.Equal(("A.B.Item", "Lib.Item"), TypeNames.Of(item, Find("Lib", "Item")));
        Assert.Equal(("Item", "Version"), TypeNames.Of(item, Find("System", "Version")));
    }

    [Fact]
    public void ElementsOfArrays_CountAsTypesOfTheMessage()
    {
        var items = new ArrayTypeSymbol(Find("Lib", "Item"), ElementNullability.Nullable);

        Assert.Equal(("Array<Lib.Item?>", "Other.Item"), TypeNames.Of(items, Find("Other", "Item")));
        Assert.Equal(("Array<Item?>", "Item"), TypeNames.Of(items, Find("Lib", "Item")));
        Assert.Equal(("Array<Array<Lib.Item?>>", "Array<Other.Item>"), TypeNames.Of(new ArrayTypeSymbol(items), new ArrayTypeSymbol(Find("Other", "Item"))));
    }

    [Fact]
    public void OnlyTheSharedNames_AreWrittenInFull()
    {
        var names = new TypeNames([Find("Lib", "Item"), Find("Other", "Item"), TypeSymbol.String]);

        Assert.Equal(["Lib.Item", "Other.Item", "String"], [names.Of(Find("Lib", "Item")), names.Of(Find("Other", "Item")), names.Of(TypeSymbol.String)]);
    }
}
