using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The instructions that pass an argument to an <c>in</c> or <c>ref readonly</c> parameter
/// (rule 10.4.2).
/// </summary>
public sealed class EmitterReadOnlyReferenceTests
{
    private static IReadOnlyList<string> MainBody(string body) => ILReader.MainBody(body, TestReferences.WithLibrary);

    [Fact]
    public void Variable_IsPassedByItsAddress()
    {
        var il = MainBody("""
            let n = 1
            ByReadOnlyReference.Variable(n)
            let o = ByReadOnlyReference()
            ByReadOnlyReference.Variable(o.Field)
            let numbers = Arrays.Numbers()
            ByReadOnlyReference.Variable(numbers[2])
            """);

        ILReader.AssertContainsRun(il, "ldloca.s 0", "call ByReadOnlyReference::Variable");
        ILReader.AssertContainsRun(il, "ldloc.1", "ldflda ByReadOnlyReference::Field", "call ByReadOnlyReference::Variable");
        ILReader.AssertContainsRun(il, "ldloc.2", "ldc.i4.2", "ldelema Int32", "call ByReadOnlyReference::Variable");
    }

    [Fact]
    public void ValueInNoVariable_IsPassedInATemporary()
    {
        ILReader.AssertContainsRun(
            MainBody("ByReadOnlyReference.Variable(5)"), "ldc.i4.5", "stloc.0", "ldloca.s 0", "call ByReadOnlyReference::Variable");
        ILReader.AssertContainsRun(
            MainBody("let n = 1\nByReadOnlyReference.Number(n)"), "ldloc.0", "conv.i8", "stloc.1", "ldloca.s 1", "call ByReadOnlyReference::Number");
    }

    [Fact]
    public void ElementOfAnArrayOfObjects_IsPassedInATemporary()
        => ILReader.AssertContainsRun(
            MainBody("let objects = Arrays.Objects()\nByReadOnlyReference.Object(objects[0])"),
            "ldloc.0", "ldc.i4.0", "ldelem.ref", "stloc.1", "ldloca.s 1", "call ByReadOnlyReference::Object");
}
