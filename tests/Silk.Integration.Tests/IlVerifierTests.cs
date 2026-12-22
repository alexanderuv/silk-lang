using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Silk.Compiler;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Integration.Tests;

/// <summary>
/// The checks that the harness runs on every program it compiles: ILVerify, and whether .NET can
/// load each type.
/// </summary>
public sealed class IlVerifierTests
{
    // Strings reach System.String both as the `string` primitive and through a type reference
    // into System.Runtime; the two only match if the reference assembly loads as one module.
    [Fact]
    public void CompiledProgram_Verifies()
    {
        var assembly = CompileUnverified("""
            func Main() {
                let name = "Silk"
                var i = 3
                while i > 0 { Print("$name ${i}"); i = i - 1 }
            }
            """);

        Assert.Empty(IlVerifier.Verify(assembly));
    }

    [Fact]
    public void StackUnderflow_IsReportedWithItsMethod()
    {
        // pop; ret on an empty stack.
        var assembly = BuildAssemblyWithBody(il =>
        {
            il.OpCode(ILOpCode.Pop);
            il.OpCode(ILOpCode.Ret);
        });

        var error = Assert.Single(IlVerifier.Verify(assembly));
        Assert.StartsWith("Broken.Program.Main: [StackUnderflow]", error, StringComparison.Ordinal);
    }

    [Fact]
    public void AssertVerifies_FailsOnInvalidIl()
    {
        var assembly = BuildAssemblyWithBody(il => il.OpCode(ILOpCode.Pop));

        var failure = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => IlVerifier.AssertVerifies(assembly));
        Assert.Contains("Broken.Program.Main", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AssertVerifies_FailsOnATypeThatDoesNotLoad()
    {
        // ILVerify checks the bodies of the methods and accepts a class that extends a sealed one.
        var assembly = BuildAssemblyWithBody(il => il.OpCode(ILOpCode.Ret), baseType: "String");
        Assert.Empty(IlVerifier.Verify(assembly));

        var failure = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => IlVerifier.AssertVerifies(assembly));
        Assert.Contains("Broken.Program", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Compiles <paramref name="source"/>, asserting there are no errors, and returns the
    /// emitted assembly without verifying it, so the test's own verification decides the outcome.
    /// </summary>
    private static byte[] CompileUnverified(string source)
    {
        var output = new InMemoryAssemblyOutput();
        var diagnostics = new Compilation(SourceText.From(source), "program").Compile(output);
        Assert.False(diagnostics.HasErrors, $"Compilation failed with errors: {string.Join(", ", diagnostics)}");
        Assert.True(output.IsWritten, "Compilation succeeded without writing an assembly");
        return [.. output.Image];
    }

    /// <summary>
    /// Builds an assembly named <c>broken</c> whose only method,
    /// <c>static void Broken.Program.Main()</c>, has the body <paramref name="emitBody"/> writes.
    /// Its class extends the type <paramref name="baseType"/> of the namespace <c>System</c>.
    /// </summary>
    private static byte[] BuildAssemblyWithBody(Action<InstructionEncoder> emitBody, string baseType = "Object")
    {
        var metadata = new MetadataBuilder();
        metadata.AddModule(0, metadata.GetOrAddString("broken.dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        metadata.AddAssembly(metadata.GetOrAddString("broken"), new Version(1, 0, 0, 0), default, default, default, AssemblyHashAlgorithm.Sha1);

        var systemRuntime = metadata.AddAssemblyReference(
            metadata.GetOrAddString("System.Runtime"),
            new Version(10, 0, 0, 0),
            default,
            metadata.GetOrAddBlob((byte[])[0xB0, 0x3F, 0x5F, 0x7F, 0x11, 0xD5, 0x0A, 0x3A]),
            default,
            default);
        var baseTypeReference = metadata.AddTypeReference(systemRuntime, metadata.GetOrAddString("System"), metadata.GetOrAddString(baseType));

        var signature = new BlobBuilder();
        new BlobEncoder(signature).MethodSignature().Parameters(0, returnType => returnType.Void(), _ => { });

        var bodies = new MethodBodyStreamEncoder(new BlobBuilder());
        var il = new InstructionEncoder(new BlobBuilder());
        emitBody(il);
        var bodyOffset = bodies.AddMethodBody(il, maxStack: 8);

        metadata.AddTypeDefinition(default, default, metadata.GetOrAddString("<Module>"), default,
            MetadataTokens.FieldDefinitionHandle(1), MetadataTokens.MethodDefinitionHandle(1));
        metadata.AddTypeDefinition(
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed,
            metadata.GetOrAddString("Broken"),
            metadata.GetOrAddString("Program"),
            baseTypeReference,
            MetadataTokens.FieldDefinitionHandle(1),
            MetadataTokens.MethodDefinitionHandle(1));
        metadata.AddMethodDefinition(
            MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
            MethodImplAttributes.IL,
            metadata.GetOrAddString("Main"),
            metadata.GetOrAddBlob(signature),
            bodyOffset,
            default);

        var image = new BlobBuilder();
        new ManagedPEBuilder(
            new PEHeaderBuilder(imageCharacteristics: Characteristics.Dll | Characteristics.ExecutableImage),
            new MetadataRootBuilder(metadata),
            bodies.Builder).Serialize(image);
        return image.ToArray();
    }
}
