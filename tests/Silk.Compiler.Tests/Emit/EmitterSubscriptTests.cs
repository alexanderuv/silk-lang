using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The instructions that read and assign array elements, and those of omitted .NET arguments
/// (runtime semantics 10.3 and 10.12).
/// </summary>
public sealed class EmitterSubscriptTests
{
    private static IReadOnlyList<string> MainBody(string body) => ILReader.MainBody(body, TestReferences.WithLibrary);

    [Fact]
    public void Element_IsReadAndAssignedByItsType()
    {
        var il = MainBody("""
            let bytes = Arrays.Bytes()
            bytes[1] = bytes[0]
            let boxes = Arrays.Boxes()
            boxes[1] = boxes[0]
            let objects = Arrays.Objects()
            objects[0] = 5
            """);

        ILReader.AssertContainsRun(il, "ldloc.0", "ldc.i4.1", "ldloc.0", "ldc.i4.0", "ldelem.u1", "stelem.i1");
        ILReader.AssertContainsRun(il, "ldloc.1", "ldc.i4.1", "ldloc.1", "ldc.i4.0", "ldelem.ref", "stelem.ref");
        ILReader.AssertContainsRun(il, "ldloc.2", "ldc.i4.0", "ldc.i4.5", "box Int32", "stelem.ref");
    }

    [Fact]
    public void StructElement_IsUsedThroughItsAddress()
    {
        var il = MainBody("""
            let spots = Arrays.Spots()
            spots[1].X = 4
            spots[1].Move(2)
            """);

        ILReader.AssertContainsRun(il, "ldloc.0", "ldc.i4.1", "ldelema Spot", "ldc.i4.4", "stfld Spot::X");
        ILReader.AssertContainsRun(il, "ldloc.0", "ldc.i4.1", "ldelema Spot", "ldc.i4.2", "call Spot::Move");
    }

    [Fact]
    public void Indexer_IsItsAccessors()
    {
        var il = MainBody("""
            let sb = System.Text.StringBuilder()
            sb[1] = "abc"[2]
            """);

        ILReader.AssertContainsRun(
            il, "ldloc.0", "ldc.i4.1", "ldstr \"abc\"", "ldc.i4.2", "callvirt String::get_Chars", "callvirt StringBuilder::set_Chars");
    }

    [Fact]
    public void OmittedArguments_AreLoadedInlineInTheirPlace()
    {
        ILReader.AssertContainsRun(
            MainBody("""let parts = "a".Split(',')"""), "ldstr \"a\"", "ldc.i4.s 44", "ldc.i4.0", "callvirt String::Split");
        ILReader.AssertContainsRun(
            MainBody("Print(Optional.Between(third: 5))"),
            "ldc.i4.1", "ldc.i4.s 25", "ldc.i4.0", "ldc.i4.0", "ldc.i4.0", "ldc.i4.1", "newobj Decimal::.ctor", "ldc.i4.5", "ldc.i4.5", "call Optional::Between");
    }
}
