using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The instructions that call .NET methods on values and create .NET objects (runtime
/// semantics 5 and 10.3).
/// </summary>
public sealed class EmitterInstanceCallTests
{
    private static bool IsLocalStore(string instruction) => instruction.StartsWith("stloc", StringComparison.Ordinal);

    [Fact]
    public void MethodOfAClass_IsCalledWithCallvirt_AlsoWhenItIsNotVirtual()
    {
        var il = ILReader.MainBody("""
            "a".Trim()
            Object().ToString()
            """);

        ILReader.AssertContainsRun(il, "ldstr \"a\"", "callvirt String::Trim");
        ILReader.AssertContainsRun(il, "newobj Object::.ctor", "callvirt Object::ToString");
        Assert.DoesNotContain(il, IsLocalStore);
    }

    [Fact]
    public void MethodOfAValueType_TakesTheAddressOfTheVariable()
    {
        var il = ILReader.Instructions("""
            func F(g: System.Guid, n: Int) {
                g.ToString()
                n.ToString()
                let m = 2
                m.ToString()
                var k = 3
                k.CompareTo(k++)
            }
            func Main() { }
            """, "F");

        ILReader.AssertInOrder(il, "ldarga.s 0", "call Guid::ToString", "ldarga.s 1", "call Int32::ToString",
            "ldloca.s 0", "call Int32::ToString", "ldloca.s 1", "call Int32::CompareTo");
        Assert.DoesNotContain(il, static instruction => instruction.StartsWith("box", StringComparison.Ordinal));
        Assert.Equal(3, il.Count(IsLocalStore)); // The two declarations and the increment
    }

    [Fact]
    public void ReceiverThatIsNotAVariable_IsStoredInATemporary()
    {
        var il = ILReader.MainBody("5.ToString()");

        Assert.Equal(["ldc.i4.5", "stloc.0", "ldloca.s 0", "call Int32::ToString", "pop"], il);
    }

    [Fact]
    public void MethodThatMayChangeItsStruct_TakesTheAddressOfAVar_AndOfACopyOfALet()
    {
        var onVar = ILReader.MainBody("""
            var s = System.Threading.SpinWait()
            s.SpinOnce()
            s.Count
            """);
        ILReader.AssertContainsRun(onVar, "stloc.0", "ldloca.s 0", "call SpinWait::SpinOnce", "ldloca.s 0", "call SpinWait::get_Count", "pop");

        var onLet = ILReader.MainBody("""
            let s = System.Threading.SpinWait()
            s.SpinOnce()
            s.Count
            """);
        ILReader.AssertContainsRun(onLet,
            "ldloc.0", "stloc.2", "ldloca.s 2", "call SpinWait::SpinOnce",
            "ldloc.0", "stloc.3", "ldloca.s 3", "call SpinWait::get_Count", "pop");
    }

    [Fact]
    public void SetterOfAReadOnlyStruct_TakesTheAddressOfALet()
    {
        var il = ILReader.MainBody("""
            let spot = System.SpotReference(System.Fields())
            spot.X = 1
            """, TestReferences.WithLibrary);

        ILReader.AssertContainsRun(il, "ldloca.s 0", "ldc.i4.1", "call SpotReference::set_X");
    }

    [Fact]
    public void InheritedVirtualMethodOfAValueType_IsConstrained()
    {
        var il = ILReader.MainBody("""
            var code = 5.GetTypeCode()
            code.ToString()
            """);

        ILReader.AssertContainsRun(il, "ldloca.s 0", "constrained. TypeCode", "callvirt Enum::ToString");
        Assert.DoesNotContain(il, static instruction => instruction.StartsWith("box", StringComparison.Ordinal));
    }

    [Fact]
    public void InheritedMethodThatIsNotVirtual_BoxesTheValue()
    {
        var il = ILReader.MainBody("5.GetType()");

        Assert.Equal(["ldc.i4.5", "box Int32", "callvirt Object::GetType", "pop"], il);
    }

    [Fact]
    public void Constructor_IsCalledWithNewobj()
    {
        var il = ILReader.MainBody("System.DateTime(2024, 1, 15)");

        Assert.Equal(["ldc.i4 2024", "ldc.i4.1", "ldc.i4.s 15", "newobj DateTime::.ctor", "pop"], il);
    }

    [Fact]
    public void ZeroValue_IsClearedInATemporary()
    {
        var il = ILReader.MainBody("let g = Guid()");

        ILReader.AssertContainsRun(il, "ldloca.s 1", "initobj Guid", "ldloc.1", "stloc.0");
    }

    [Fact]
    public void OmittedArgument_OfADotNetType_IsPassedAsItsZeroValue()
    {
        var il = ILReader.Instructions("""
            func F(g: System.Guid = System.Guid(), b: System.Text.StringBuilder = System.Text.StringBuilder()) { }
            func Main() { F() }
            """);

        ILReader.AssertContainsRun(il, "ldloca.s 0", "initobj Guid", "ldloc.0", "ldnull", "ldc.i4.3", "call F$default");
    }

    [Fact]
    public void Receiver_IsStoredBeforeTheArgumentsThatAre()
    {
        var il = ILReader.Instructions("""
            func Text() = "abc"
            func One() = 1
            func Two() = 2
            func Main() {
                Text().Substring(length: One(), startIndex: Two())
            }
            """);

        ILReader.AssertInOrder(il, "call Text", "stloc.0", "call One", "stloc.1", "ldloc.0", "call Two", "ldloc.1", "callvirt String::Substring");
    }

    [Fact]
    public void MaxStack_CountsTheReceiver()
        => Assert.Equal(3, ILReader.MaxStack("func Main() { let padded = \"a\".PadLeft(4, '0') }"));
}
