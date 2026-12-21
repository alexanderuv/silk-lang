using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Emit;
using Silk.Compiler.References;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests;

/// <summary>
/// Which reference assemblies a compilation reads, what it refers to in them, and how it
/// reports those it cannot use.
/// </summary>
public sealed class CompilationReferencesTests : IDisposable
{
    private const string HelloWorld = "func Main() { Print(\"Hello\") }";

    private readonly TemporaryDirectory _directory = new();

    /// <summary>Options that look for the reference pack only in the temporary directory.</summary>
    private CompilationOptions Isolated => CompilationOptions.Default with { DotNetRoots = [_directory.FullPath] };

    public void Dispose() => _directory.Dispose();

    private static ImmutableArray<byte> Compile(string source, CompilationOptions options)
    {
        var output = new InMemoryAssemblyOutput();
        var diagnostics = new Compilation(SourceText.From(source), "program", options).Compile(output);
        Assert.Empty(diagnostics);
        IlVerifier.AssertVerifies([.. output.Image]);
        return output.Image;
    }

    /// <summary>
    /// Compiles <paramref name="source"/>, asserting that nothing is written, and returns each
    /// diagnostic as <c>id start: message</c>.
    /// </summary>
    private static string[] CompileWithErrors(string source, CompilationOptions options)
    {
        var output = new InMemoryAssemblyOutput();
        var diagnostics = new Compilation(SourceText.From(source), "program", options).Compile(output);
        Assert.True(diagnostics.HasErrors);
        Assert.False(output.IsWritten);
        return [.. diagnostics.Select(diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Span.Start}: {diagnostic.Message}")];
    }

    private static List<string> AssemblyReferences(ImmutableArray<byte> image)
    {
        using var pe = new PEReader(image);
        var reader = pe.GetMetadataReader();
        return [.. reader.AssemblyReferences.Select(handle => reader.GetAssemblyReference(handle).GetAssemblyName().FullName)];
    }

    [Fact]
    public void MissingPack_IsOneErrorThatListsTheFoldersSearched()
    {
        var first = _directory.Combine("first");
        var second = _directory.Combine("second");
        var folders = string.Join(", ", new[] { first, second }.Select(root => Path.Combine(root, "packs", "Microsoft.NETCore.App.Ref")));

        Assert.Equal(
            [$"SILK2062 0: The reference assemblies for .NET 10 were not found; install the .NET 10 SDK. Searched: {folders}"],
            CompileWithErrors(HelloWorld, CompilationOptions.Default with { DotNetRoots = [first, second] }));
    }

    [Fact]
    public void MissingPack_IsReportedWithTheSyntaxErrors()
    {
        var errors = CompileWithErrors("func Main() { let x = }", Isolated);

        Assert.Equal(2, errors.Length);
        Assert.StartsWith("SILK2062 0:", errors[0], StringComparison.Ordinal);
        Assert.StartsWith("SILK1002 22:", errors[1], StringComparison.Ordinal);
    }

    [Fact]
    public void CorruptFrameworkAssembly_IsAnErrorNamingTheFile()
    {
        var path = Path.Combine(TestReferences.CopyPackTo(_directory.FullPath), "System.Runtime.dll");
        File.WriteAllText(path, "not an assembly");

        Assert.Equal(
            [$"SILK2063 0: Cannot read the reference assembly '{path}': it is not a valid .NET assembly"],
            CompileWithErrors(HelloWorld, Isolated));
    }

    [Fact]
    public void EveryUnreadableReference_IsReported()
    {
        var missing = _directory.Combine("Missing.dll");
        var truncated = _directory.Combine("Truncated.dll");
        File.WriteAllBytes(truncated, new TestAssembly("Truncated") { Types = [("Lib", "Thing")] }.Build()[..600]);

        Assert.Equal(
            [
                $"SILK2063 0: Cannot read the reference assembly '{missing}': the file does not exist",
                $"SILK2063 0: Cannot read the reference assembly '{truncated}': it is not a valid .NET assembly",
            ],
            CompileWithErrors(HelloWorld, CompilationOptions.Default with { ReferencePaths = [missing, truncated] }));
    }

    [Fact]
    public void CorruptMember_IsAnErrorNamingTheFile()
    {
        // Only the signatures of Console's methods are damaged, so the assembly can be opened.
        var path = Path.Combine(TestReferences.CopyPackTo(_directory.FullPath), "System.Console.dll");
        var image = File.ReadAllBytes(path);
        using (var pe = new PEReader([.. image]))
        {
            var reader = pe.GetMetadataReader();
            var blobs = pe.PEHeaders.MetadataStartOffset + reader.GetHeapMetadataOffset(HeapIndex.Blob);
            foreach (var method in reader.MethodDefinitions.Select(reader.GetMethodDefinition))
            {
                // One byte of length, the header, the parameter count, and the return type
                image[blobs + MetadataTokens.GetHeapOffset(method.Signature) + 3] = 0x7f;
            }
        }

        File.WriteAllBytes(path, image);

        Assert.Equal(
            [$"SILK2063 0: Cannot read the reference assembly '{path}': it is not a valid .NET assembly"],
            CompileWithErrors(HelloWorld, Isolated));
    }

    [Fact]
    public void MissingMethodTheCompilerNeeds_IsAnErrorNamingTheFile()
    {
        var path = Path.Combine(TestReferences.CopyPackTo(_directory.FullPath), "System.Console.dll");
        File.WriteAllBytes(path, new TestAssembly("System.Console") { Types = [("System", "Console")] }.Build());

        Assert.Equal(
            [$"SILK2063 0: Cannot read the reference assembly '{path}': 'System.Console' has no method 'WriteLine(String)'"],
            CompileWithErrors(HelloWorld, Isolated));
    }

    [Fact]
    public void TypeOnlyTheHostHas_IsNotFound()
    {
        File.Delete(Path.Combine(TestReferences.CopyPackTo(_directory.FullPath), "System.Console.dll"));

        Assert.Equal(
            ["SILK2014 0: The type 'System.Console' could not be found"],
            CompileWithErrors(HelloWorld, Isolated));
    }

    [Fact]
    public void References_HaveTheIdentityOfTheReferenceAssemblies()
    {
        Assert.Equal(
            [
                "System.Runtime, Version=10.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a",
                "System.Console, Version=10.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a",
            ],
            AssemblyReferences(Compile(HelloWorld, CompilationOptions.Default)));
    }

    [Fact]
    public void Version_ComesFromTheReferenceAssembly()
    {
        var folder = TestReferences.CopyPackTo(_directory.FullPath);
        var path = Path.Combine(folder, "System.Runtime.dll");
        var image = File.ReadAllBytes(path);
        using (var pe = new PEReader([.. image]))
        {
            // The Assembly row starts with a 4-byte hash algorithm, then the major version.
            var reader = pe.GetMetadataReader();
            image[pe.PEHeaders.MetadataStartOffset + reader.GetTableMetadataOffset(TableIndex.Assembly) + 4] = 42;
        }

        File.WriteAllBytes(path, image);

        Assert.StartsWith("System.Runtime, Version=42.0.0.0,", Assert.Single(AssemblyReferences(CompileUnverified("func Main() { }", Isolated))), StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyTheAssembliesOfTheTypesUsed_AreReferenced()
    {
        var extra = _directory.Combine("Lib.dll");
        File.WriteAllBytes(extra, new TestAssembly("Lib") { Types = [("Lib", "Thing")] }.Build());
        var options = CompilationOptions.Default with { ReferencePaths = [extra] };

        var reference = Assert.Single(AssemblyReferences(Compile("func Main() { let s = \"a\" + 1 }", options)));
        Assert.StartsWith("System.Runtime,", reference, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PackInAnotherFolder_GivesTheSameBytes()
    {
        TestReferences.CopyPackTo(_directory.FullPath);
        const string source = """
            func Greet(name: String = "you", times: Int = 2 * 3): String = "$name $times ${1.5} ${name == "you"} ${times + 1}"
            func Main() { Print(Greet()) }
            """;

        var image = Compile(source, Isolated);

        Assert.Equal(Compile(source, CompilationOptions.Default).ToArray(), image.ToArray());
        var run = await ProgramRunner.RunImageAsync(image);
        Assert.Null(run.Exception);
        Assert.Equal("you 6 1.5 true 7\n", run.Output);
    }

    [Fact]
    public void HelloWorld_ReadsOnlyTheMembersOfTheTypesItUses()
    {
        CoreTypes? used = null;
        var diagnostics = new Compilation(SourceText.From(HelloWorld), CompilationOptions.Default, (program, core) =>
        {
            used = core;
            return new Emitter(program, "program", core).Emit();
        }).Compile(new InMemoryAssemblyOutput());

        Assert.Empty(diagnostics);
        Assert.NotNull(used);
        Assert.True(used.Console.HasReadMembers);
        Assert.False(used.Convert.HasReadMembers);
        Assert.False(used.References.FindType("System.Text", "StringBuilder")?.HasReadMembers);
    }

    [Fact]
    public void ReferencePaths_AreNeverADefaultArray()
    {
        Assert.Empty(CompilationOptions.Default.ReferencePaths);
        Assert.Empty((CompilationOptions.Default with { ReferencePaths = default }).ReferencePaths);
    }

    /// <summary>
    /// Compiles against a changed framework, which the program cannot be verified against.
    /// </summary>
    private static ImmutableArray<byte> CompileUnverified(string source, CompilationOptions options)
    {
        var output = new InMemoryAssemblyOutput();
        Assert.Empty(new Compilation(SourceText.From(source), "program", options).Compile(output));
        return output.Image;
    }
}
