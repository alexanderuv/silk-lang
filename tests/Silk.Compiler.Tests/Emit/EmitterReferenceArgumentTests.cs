using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Testing;

namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The instructions that pass a variable to a <c>ref</c> or <c>out</c> parameter (rule 4.19.1).
/// </summary>
public sealed class EmitterReferenceArgumentTests
{
    private static IReadOnlyList<string> MainBody(string body) => ILReader.MainBody(body, TestReferences.WithLibrary);

    [Fact]
    public void Variable_IsPassedByItsAddress_WithoutACopy()
    {
        var il = MainBody("""
            var n: Int
            ByReference.Get(&n, 1)
            let o = ByReference()
            ByReference.Marshalled(&o.Field)
            ByReference.Marshalled(&ByReference.Shared)
            let numbers = Arrays.Numbers()
            ByReference.Marshalled(&numbers[2])
            """);

        ILReader.AssertContainsRun(il, "ldloca.s 0", "ldc.i4.1", "call ByReference::Get");
        ILReader.AssertContainsRun(il, "ldloc.1", "ldflda ByReference::Field", "call ByReference::Marshalled");
        ILReader.AssertContainsRun(il, "ldsflda ByReference::Shared", "call ByReference::Marshalled");
        ILReader.AssertContainsRun(il, "ldloc.2", "ldc.i4.2", "ldelema Int32", "call ByReference::Marshalled");
    }

    [Fact]
    public void VolatileField_IsPassedWithoutThePrefix() // Which no instruction that loads an address has
    {
        var il = MainBody("let o = ByReference()\nByReference.Marshalled(&o.Volatile)");

        ILReader.AssertContainsRun(il, "ldloc.0", "ldflda ByReference::Volatile", "call ByReference::Marshalled");
    }

    [Fact]
    public void ReorderedVariable_IsHeldInALocalThatRefersToIt()
    {
        const string body = """
            let numbers = Arrays.Numbers()
            let text = "a"
            ByReference.Add(amount: text.Length, value: &numbers[0])
            ByReference().Pair(variable: &numbers[0], value: text.Length)
            """;

        var il = MainBody(body);

        // The element is found after the length, and before it in the second call.
        ILReader.AssertContainsRun(il, "ldloc.0", "ldc.i4.0", "ldelema Int32", "ldloc.2", "call ByReference::Add");
        ILReader.AssertContainsRun(il, "ldloc.0", "ldc.i4.0", "ldelema Int32", "stloc.s 4");
        ILReader.AssertContainsRun(il, "ldloc.1", "callvirt String::get_Length", "ldloc.s 4", "callvirt ByReference::Pair");

        // The signature of the locals ends with an Int32& (ECMA-335 II.23.1.16).
        Assert.Equal([(byte)SignatureTypeCode.ByReference, (byte)SignatureTypeCode.Int32], LocalSignature($"func Main() {{\n{body}\n}}")[^2..]);
    }

    [Fact]
    public void ReorderedLocal_IsPassedByItsAddress()
        => ILReader.AssertContainsRun(
            MainBody("var n = 1\nByReference().Pair(variable: &n, value: 2)"), "ldc.i4.2", "ldloca.s 0", "callvirt ByReference::Pair");

    private static byte[] LocalSignature(string source)
    {
        using var pe = new PEReader(new MemoryStream(ILReader.CompileToBytes(source, options: TestReferences.WithLibrary)));
        var reader = pe.GetMetadataReader();
        var main = reader.MethodDefinitions.Select(reader.GetMethodDefinition).Single(method => reader.GetString(method.Name) == "Main");
        return reader.GetBlobBytes(reader.GetStandaloneSignature(pe.GetMethodBody(main.RelativeVirtualAddress).LocalSignature).Signature);
    }
}
