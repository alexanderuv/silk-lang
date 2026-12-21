using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The instructions that read and assign .NET properties, fields and constants (runtime
/// semantics 10.3 and 10.12).
/// </summary>
public sealed class EmitterMemberTests
{
    [Fact]
    public void Property_IsReadAndAssignedThroughItsAccessors()
    {
        var il = ILReader.MainBody("""
            let sb = System.Text.StringBuilder()
            sb.Capacity = sb.Length
            Environment.ExitCode = 3
            """);

        ILReader.AssertContainsRun(il, "ldloc.0", "ldloc.0", "callvirt StringBuilder::get_Length", "callvirt StringBuilder::set_Capacity");
        ILReader.AssertContainsRun(il, "ldc.i4.3", "call Environment::set_ExitCode");
    }

    [Fact]
    public void PropertyOfAStruct_TakesItsAddress()
    {
        var il = ILReader.MainBody("""
            var spot = System.Spot(1)
            spot.Y = spot.Y
            """, TestReferences.WithLibrary);

        ILReader.AssertContainsRun(il, "ldloca.s 0", "ldloca.s 0", "call Spot::get_Y", "call Spot::set_Y");
    }

    [Fact]
    public void Constant_IsLoadedInline()
    {
        var il = ILReader.MainBody("""
            let a = Int.MaxValue
            let b = Math.PI
            let c = Constants.Text
            let d = Constants.UInt64
            let e = Constants.NoText
            let f = DayOfWeek.Friday
            """, TestReferences.WithLibrary);

        Assert.Equal(
        [
            "ldc.i4 2147483647", "stloc.0",
            "ldc.r8 3.141592653589793", "stloc.1",
            "ldstr \"a \"text\"\"", "stloc.2",
            "ldc.i8 -1", "stloc.3",
            "ldnull", "stloc.s 4",
            "ldc.i4.5", "stloc.s 5",
        ], il);
    }

    [Fact]
    public void Field_IsReadAndAssignedThroughTheObjectOrAddress()
    {
        var il = ILReader.MainBody("""
            var line = System.Line()
            line.From.X = 4
            let x = line.From.X
            let fields = System.Fields()
            fields.Spot.X = 5
            fields.Narrow = 6
            let total = System.Fields.Total
            System.Fields.SharedSpot.X = 7
            Print(System.Spot(1).X)
            """, TestReferences.WithLibrary);

        ILReader.AssertContainsRun(il, "ldloca.s 0", "ldflda Line::From", "ldc.i4.4", "stfld Spot::X");
        ILReader.AssertContainsRun(il, "ldloca.s 0", "ldflda Line::From", "ldfld Spot::X");
        ILReader.AssertContainsRun(il, "ldflda Fields::Spot", "ldc.i4.5", "stfld Spot::X");
        ILReader.AssertContainsRun(il, "ldc.i4.6", "stfld Fields::Narrow");
        ILReader.AssertContainsRun(il, "ldsfld Fields::Total");
        ILReader.AssertContainsRun(il, "ldsflda Fields::SharedSpot", "ldc.i4.7", "stfld Spot::X");
        ILReader.AssertContainsRun(il, "newobj Spot::.ctor", "ldfld Spot::X");
    }

    [Fact]
    public void VolatileField_IsReadAndAssignedWithThePrefix()
    {
        var il = ILReader.MainBody("""
            let fields = System.Fields()
            fields.Flag = 1
            let flag = fields.Flag
            System.Fields.SharedFlag = System.Fields.SharedFlag
            fields.Flag.ToString()
            """, TestReferences.WithLibrary);

        ILReader.AssertContainsRun(il, "ldc.i4.1", "volatile.", "stfld Fields::Flag");
        ILReader.AssertContainsRun(il, "volatile.", "ldsfld Fields::SharedFlag", "volatile.", "stsfld Fields::SharedFlag");
        // Its address would lead to a read that is not volatile.
        ILReader.AssertInOrder(il, "volatile.", "ldfld Fields::Flag", "volatile.", "ldfld Fields::Flag", "call Int32::ToString");
        Assert.DoesNotContain(il, static instruction => instruction.StartsWith("ldflda", StringComparison.Ordinal));
    }

    [Fact]
    public void Increment_WhoseValueIsNotUsed_LeavesNone()
        => Assert.DoesNotContain("pop", ILReader.MainBody("let sb = System.Text.StringBuilder()\nsb.Length++"));
}
