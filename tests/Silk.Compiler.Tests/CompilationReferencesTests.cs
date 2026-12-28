using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Emit;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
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

    private static readonly TestAssembly Lib = new("Lib") { Types = [("Lib", "Thing")] };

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

    /// <summary>
    /// Asserts that referencing all of <paramref name="references"/> reports each, for its reason.
    /// </summary>
    private static void AssertUnreadable(params (string Path, string Reason)[] references)
        => Assert.Equal(
            references.Select(reference => $"SILK2063 0: Cannot read the reference assembly '{reference.Path}': {reference.Reason}"),
            CompileWithErrors(HelloWorld, CompilationOptions.Default with { ReferencePaths = [.. references.Select(reference => reference.Path)] }));

    /// <summary>
    /// Gives the metadata of <paramref name="image"/> a negative number of streams, for which
    /// the metadata reader throws an <see cref="OverflowException"/>.
    /// </summary>
    private static byte[] WithNegativeStreamCount(byte[] image)
    {
        using var pe = new PEReader([.. image]);
        var metadata = image.AsSpan(pe.PEHeaders.MetadataStartOffset);

        // The metadata root: 12 bytes, the length of the version string and the string, 2 bytes
        // of flags, and the number of streams (ECMA-335 II.24.2.1).
        var count = 16 + BinaryPrimitives.ReadInt32LittleEndian(metadata[12..]) + 2;
        BinaryPrimitives.WriteInt16LittleEndian(metadata[count..], -1);
        return image;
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
        File.WriteAllBytes(truncated, Lib.Build()[..600]);
        var module = _directory.Combine("Module.dll");
        File.WriteAllBytes(module, new TestAssembly("Module") { IsModule = true, Types = [("Lib", "Thing")] }.Build());
        var negativeCount = _directory.Combine("NegativeCount.dll");
        File.WriteAllBytes(negativeCount, WithNegativeStreamCount(Lib.Build()));
        var large = _directory.Combine("Large.dll");
        using (var stream = File.Create(large))
            stream.SetLength(int.MaxValue + 1L);

        AssertUnreadable(
            (missing, "the file does not exist"),
            (_directory.FullPath, "it is a folder, not a file"),
            (truncated, "it is not a valid .NET assembly"),
            (module, "it is not a valid .NET assembly"),
            (negativeCount, "it is not a valid .NET assembly"),
            (large, "it is larger than 2 GB"));
    }

    [Fact]
    public void ReferenceThatCannotBeOpened_IsAnErrorNamingTheFile()
    {
        var path = _directory.Combine("Lib.dll");
        File.WriteAllBytes(path, Lib.Build());

        // Held open without sharing: opening it again is an IOException.
        using var open = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var error = Assert.Single(CompileWithErrors(HelloWorld, CompilationOptions.Default with { ReferencePaths = [path] }));

        Assert.StartsWith($"SILK2063 0: Cannot read the reference assembly '{path}': ", error, StringComparison.Ordinal);
    }

    [Fact]
    public void ReferenceWithoutReadPermission_IsAnErrorNamingTheFile()
    {
        // Windows has no such mode, and a privileged process can read the file anyway.
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
            return;

        var path = _directory.Combine("Lib.dll");
        File.WriteAllBytes(path, Lib.Build());
        File.SetUnixFileMode(path, UnixFileMode.None);

        var error = Assert.Single(CompileWithErrors(HelloWorld, CompilationOptions.Default with { ReferencePaths = [path] }));

        Assert.StartsWith($"SILK2063 0: Cannot read the reference assembly '{path}': ", error, StringComparison.Ordinal);
    }

    [Fact]
    public void CorruptType_IsAnErrorNamingTheFile()
    {
        var path = Path.Combine(TestReferences.CopyPackTo(_directory.FullPath), "System.Console.dll");
        var image = new TestAssembly("System.Console") { Types = [("System", "Console")] }.Build();
        using (var pe = new PEReader([.. image]))
        {
            // The base type of the TypeDef in row 2, after 4 bytes of attributes and two 2-byte
            // names: its low bits name the table, and 3 names none.
            var reader = pe.GetMetadataReader();
            var row = pe.PEHeaders.MetadataStartOffset + reader.GetTableMetadataOffset(TableIndex.TypeDef) + reader.GetTableRowSize(TableIndex.TypeDef);
            image[row + 8] = 0x07;
        }

        File.WriteAllBytes(path, image);

        Assert.Equal(
            [$"SILK2063 0: Cannot read the reference assembly '{path}': it is not a valid .NET assembly"],
            CompileWithErrors(HelloWorld, Isolated));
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
    public void CorruptMember_FoundWhileBinding_IsReportedWithTheSyntaxErrors()
    {
        // The only method of Thing has a signature that ends too early.
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib") { Types = [("System", "Thing")], Methods = [("M", [0x00, 0x01])] }.Build());

        Assert.Equal(
            [
                $"SILK2063 0: Cannot read the reference assembly '{path}': it is not a valid .NET assembly",
                "SILK1007 33: Expected parameter name",
            ],
            CompileWithErrors("func Main() { Thing.M() }\nfunc F(} ", CompilationOptions.Default with { ReferencePaths = [path] }));
    }

    [Fact]
    public void CorruptMember_FoundWhileBinding_KeepsTheErrorsFoundBefore()
    {
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib") { Types = [("System", "Thing")], Methods = [("M", [0x00, 0x01])] }.Build());

        var errors = CompileWithErrors("func Main() { Print(nope); Thing.M(); Print(nope) }", CompilationOptions.Default with { ReferencePaths = [path] });

        Assert.Equal(["SILK2063", "SILK2001"], errors.Select(error => error[..8]));
    }

    [Theory]
    [InlineData("Optional.Values()", 0xFB)] // The default values of parameters
    [InlineData("Optional.Values()", 0x00)]
    [InlineData("Constants.Single", 0xFB)] // The value of a field
    [InlineData("Constants.Single", 0x00)]
    public void ConstantOfAnUnknownType_IsAnErrorNamingTheFile(string expression, byte typeCode)
    {
        var path = _directory.Combine("Silk.TestLibrary.dll");
        var image = File.ReadAllBytes(typeof(Library).Assembly.Location);
        using (var pe = new PEReader([.. image]))
        {
            // A row starts with the type of its constant (ECMA-335 II.22.9).
            var reader = pe.GetMetadataReader();
            var table = pe.PEHeaders.MetadataStartOffset + reader.GetTableMetadataOffset(TableIndex.Constant);
            for (var row = 0; row < reader.GetTableRowCount(TableIndex.Constant); row++)
                image[table + row * reader.GetTableRowSize(TableIndex.Constant)] = typeCode;
        }

        File.WriteAllBytes(path, image);

        Assert.Equal(
            [$"SILK2063 0: Cannot read the reference assembly '{path}': it is not a valid .NET assembly"],
            CompileWithErrors($"func Main() {{ Print({expression}) }}", CompilationOptions.Default with { ReferencePaths = [path] }));
    }

    [Fact]
    public void MemberNotFound_WhenABaseTypeIsNotReferenced_NamesTheAssemblyOfTheBaseType()
    {
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            TypeReferences = [("Other", "Other.Space", "Missing")],
            BaseType = MetadataTokens.TypeReferenceHandle(1),
        }.Build());

        Assert.Equal(
            ["SILK2070 20: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced"],
            CompileWithErrors("func Main() { Thing.M(1) }", CompilationOptions.Default with { ReferencePaths = [path] }));
    }

    [Fact]
    public void DefaultValue_ThatIsNotOneOfItsParameter_MustBeGiven()
    {
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            Methods = [("M", [0x00, 0x01, 0x01, 0x08])], // static void M(int value)
            DefaultValue = "text",
        }.Build());

        Assert.Equal(
            ["SILK2050 22: No argument for parameter 'value' of 'Thing.M'"],
            CompileWithErrors("func Main() { Thing.M() }", CompilationOptions.Default with { ReferencePaths = [path] }));
    }

    [Theory]
    [InlineData("let x: IDisposable = Thing.M()", "SILK2070 35: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Thing.M()[0] = 1", "SILK2070 23: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("let x: Any = Thing.M()")]
    [InlineData("let x: Int = Thing.M()", "SILK2009 27: Cannot convert type 'Thing' to 'Int'")]
    [InlineData("Print(Thing.M() == System.IO.Stream.Null)", "SILK2070 30: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Print(System.IO.Stream.Null != Thing.M())", "SILK2070 42: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Print(System.IO.Stream.Null === Thing.M())", "SILK2070 42: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Print(Thing.M() == Thing.M())")]
    [InlineData("Print(Thing.M() == 1)", "SILK2020 30: Operator '==' cannot be applied to operands of type 'Thing' and 'Int'")]
    [InlineData("Print(\"a\" === Thing.M())", "SILK2020 24: Operator '===' cannot be applied to operands of type 'String' and 'Thing'")]
    [InlineData("Print(Thing.M() + 1)", "SILK2070 30: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Print(1 < Thing.M())", "SILK2070 22: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Print(-Thing.M())", "SILK2070 20: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Print(Thing.Many() === Guid().GetType().GetInterfaces())", "SILK2070 33: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Print(Thing.M() is System.IO.Stream)", "SILK2070 30: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Print(System.IO.Stream.Null !is Thing)", "SILK2070 42: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Thing.M() as System.IO.Stream", "SILK2070 24: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Print(Thing.M() is IDisposable)")]
    [InlineData("Print(Thing.M() is Int)", "SILK2275 30: A value of type 'Thing' can never be a 'Int'")]
    [InlineData("Print(Thing.Many() === \"a\".ToCharArray())", "SILK2020 33: Operator '===' cannot be applied to operands of type 'Array<Thing>' and 'Array<Char>'")]
    public void ConversionOrComparison_WhenABaseTypeIsNotReferenced_NamesTheAssemblyOfTheBaseType(string statement, params string[] expected)
    {
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            TypeReferences = [("Other", "Other.Space", "Missing")],
            BaseType = MetadataTokens.TypeReferenceHandle(1),
            NullableContexts = [(TestAssembly.ModuleOwner, 1)],
            Methods = [("M", [0x00, 0x00, 0x12, 0x08]), ("Many", [0x00, 0x00, 0x1D, 0x12, 0x08])], // static Thing M(), static Thing[] Many()
        }.Build());

        // The programs without an error cannot be verified, because 'Other' does not exist.
        var diagnostics = new Compilation(SourceText.From($"func Main() {{ {statement} }}"), "program", CompilationOptions.Default with { ReferencePaths = [path] })
            .Compile(new InMemoryAssemblyOutput());

        Assert.Equal(expected, diagnostics.Select(diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Span.Start}: {diagnostic.Message}"));
    }

    [Theory]
    [InlineData("Object", 0x12, "let x: IDisposable = Thing.M()", "SILK2070 35: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Object", 0x12, "Print(Thing.M() < Thing.M())", "SILK2070 30: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("Object", 0x12, "Print(Thing.M() + Thing.M())", "SILK2020 30: Operator '+' cannot be applied to operands of type 'Thing' and 'Thing'")]
    [InlineData("Object", 0x12, "let x: System.IO.Stream = Thing.M()", "SILK2009 40: Cannot convert type 'Thing' to 'Stream'")]
    [InlineData("ValueType", 0x11, "let x: IDisposable = Thing.M()", "SILK2070 35: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced")]
    [InlineData("ValueType", 0x11, "let x: Array = Thing.M()", "SILK2009 29: Cannot convert type 'Thing' to 'Array'")]
    public void ConversionOrOrdering_WhenAnInterfaceIsNotReferenced_NamesItsAssemblyOnlyForAnInterface(string baseType, byte typeCode, string statement, string expected)
    {
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            TypeReferences = [("Other", "Other.Space", "Missing"), ("System.Runtime", "System", baseType)],
            BaseType = MetadataTokens.TypeReferenceHandle(2),
            Interface = MetadataTokens.TypeReferenceHandle(1),
            NullableContexts = [(TestAssembly.ModuleOwner, 1)],
            Methods = [("M", [0x00, 0x00, typeCode, 0x08])], // static Thing M()
        }.Build());

        Assert.Equal(
            [expected],
            CompileWithErrors($"func Main() {{ {statement} }}", CompilationOptions.Default with { ReferencePaths = [path] }));
    }

    /// <summary>
    /// What a class would inherit is not known when a base type of its base class is not, so the class cannot be extended.
    /// </summary>
    [Fact]
    public void ClassWhoseBaseTypeIsNotReferenced_CannotBeExtended()
    {
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            TypeReferences = [("Other", "Other.Space", "Missing")],
            BaseType = MetadataTokens.TypeReferenceHandle(1),
            Methods = [(".ctor", [0x20, 0x00, 0x01])],
        }.Build());

        Assert.Equal(
            ["SILK2070 10: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced"],
            CompileWithErrors("class C : Thing()\nfunc Main() { C().Unknown }", CompilationOptions.Default with { ReferencePaths = [path] }));
    }

    /// <summary>
    /// So whether a struct of the program is formattable, which decides its text, is always known.
    /// </summary>
    [Theory]
    [InlineData("struct S : Thing", 11)]
    [InlineData("interface I : Thing; struct S : I", 14)]
    public void InterfaceThatExtendsOneThatIsNotReferenced_CannotBeImplemented(string declarations, int position)
    {
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            TypeReferences = [("Other", "Other.Space", "Missing")],
            IsInterface = true,
            Interface = MetadataTokens.TypeReferenceHandle(1),
        }.Build());

        Assert.Equal(
            [$"SILK2070 {position}: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced"],
            CompileWithErrors($"{declarations}\nfunc Main() {{ Print(S()) }}", CompilationOptions.Default with { ReferencePaths = [path] }));
    }

    /// <summary>
    /// The interfaces of a .NET base class are supertypes of the class too, so a missing one may be the target.
    /// </summary>
    [Fact]
    public void ConversionOfASubclass_WhenAnInterfaceOfItsBaseClassIsNotReferenced_NamesTheAssembly()
    {
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            TypeReferences = [("Other", "Other.Space", "Missing"), ("System.Runtime", "System", "Object")],
            BaseType = MetadataTokens.TypeReferenceHandle(2),
            Interface = MetadataTokens.TypeReferenceHandle(1),
            Methods = [(".ctor", [0x20, 0x00, 0x01])],
        }.Build());

        Assert.Equal(
            [
                "SILK2070 53: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced",
                "SILK2009 84: Cannot convert type 'C' to 'Stream'",
            ],
            CompileWithErrors(
                "class C : Thing()\nfunc Main() { let x: IDisposable = C(); let y: System.IO.Stream = C() }",
                CompilationOptions.Default with { ReferencePaths = [path] }));
    }

    [Fact]
    public void MethodWithATypeItsAssemblyDoesNotHave_IsAnErrorAboutTheReferencedVersion()
    {
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            TypeReferences = [("System.Runtime", "System", "AddedLater")],
            Methods = [("M", [0x00, 0x01, 0x01, 0x12, 0x05])],
        }.Build());

        Assert.Equal(
            ["SILK2071 20: The type 'System.AddedLater' is not in the referenced version of the assembly 'System.Runtime'"],
            CompileWithErrors("func Main() { Thing.M(1) }", CompilationOptions.Default with { ReferencePaths = [path] }));
    }

    [Fact]
    public void MethodWithAModifierOrFeatureThatIsNotKnown_IsAnErrorAtItsName()
    {
        const string Error = "cannot be used from Silk because it uses a modifier or feature that this compiler does not know";
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            // void M(int modreq(Thing)) and void N(int)
            Methods = [("M", [0x00, 0x01, 0x01, 0x1f, 0x08, 0x08]), ("N", [0x00, 0x01, 0x01, 0x08])],
            RequiredFeature = ("N", "Future", false),
        }.Build());

        Assert.Equal(
            [$"SILK2069 20: 'Thing.M' {Error}", $"SILK2069 32: 'Thing.N' {Error}"],
            CompileWithErrors("func Main() { Thing.M(1); Thing.N(1) }", CompilationOptions.Default with { ReferencePaths = [path] }));
    }

    [Fact]
    public void MethodWithATypeThatIsNotReferenced_IsAnErrorNamingItsAssembly()
    {
        // void M(T), T being the TypeRef in row 1; 0x12 is a class.
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib")
        {
            Types = [("System", "Thing")],
            TypeReferences = [("Other", "Other.Space", "Missing")],
            Methods = [("M", [0x00, 0x01, 0x01, 0x12, 0x05])],
        }.Build());

        Assert.Equal(
            ["SILK2070 20: The type 'Other.Space.Missing' is defined in the assembly 'Other', which is not referenced"],
            CompileWithErrors("func Main() { Thing.M(1) }", CompilationOptions.Default with { ReferencePaths = [path] }));
    }

    [Fact]
    public void ImportedType_ThatAnotherReferenceForwards_IsOneType()
    {
        // void M(T), T being the TypeRef in row 1, which names the assembly that forwards the type.
        var user = Path.Combine(_directory.FullPath, "User.dll");
        File.WriteAllBytes(user, new TestAssembly("User")
        {
            Types = [("Lib.Users", "User")],
            TypeReferences = [("Facade", "Lib", "Thing")],
            Methods = [("M", [0x00, 0x01, 0x01, 0x12, 0x05])],
        }.Build());
        var facade = Path.Combine(_directory.FullPath, "Facade.dll");
        File.WriteAllBytes(facade, new TestAssembly("Facade") { Forwarders = [("Lib", "Thing", "Lib")] }.Build());
        var lib = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(lib, Lib.Build());

        var output = new InMemoryAssemblyOutput();
        var source = SourceText.From("import Lib; import Lib.Users.User\nfunc F(thing: Thing) { User.M(thing) }\nfunc Main() { }");
        var diagnostics = new Compilation(source, "program", CompilationOptions.Default with { ReferencePaths = [user, facade, lib] }).Compile(output);

        Assert.Empty(diagnostics);
        IlVerifier.AssertVerifies([.. output.Image], user, facade, lib);
        Assert.Equal(["System.Runtime", "Lib", "User"], AssemblyReferences(output.Image).Select(name => name.Split(',')[0]));
    }

    [Theory]
    [InlineData("func Main() { Thing.M() }")]
    [InlineData("namespace App; import Thing; func Main() { Thing.M() }")]
    [InlineData("namespace App; func Main() { Thing.M() }", "SILK2001 29: The name 'Thing' does not exist in the current context")]
    public void TypeInTheRootNamespace_IsThatOfAFileWithoutANamespace(string source, params string[] expected)
    {
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        File.WriteAllBytes(path, new TestAssembly("Lib") { Types = [("", "Thing")], Methods = [("M", [0x00, 0x00, 0x01])] }.Build());

        var output = new InMemoryAssemblyOutput();
        var diagnostics = new Compilation(SourceText.From(source), "program", CompilationOptions.Default with { ReferencePaths = [path] }).Compile(output);

        Assert.Equal(expected, diagnostics.Select(diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Span.Start}: {diagnostic.Message}"));
        if (output.IsWritten)
            IlVerifier.AssertVerifies([.. output.Image], path);
    }

    /// <summary>
    /// The compiler gives them all the same empty name, which is no error in a declaration of the program.
    /// </summary>
    [Fact]
    public void MethodWithSeveralUnnamedParameters_CanBeCalled()
    {
        var path = Path.Combine(_directory.FullPath, "Lib.dll");
        // static void M(int, int)
        File.WriteAllBytes(path, new TestAssembly("Lib") { Types = [("", "Thing")], Methods = [("M", [0x00, 0x02, 0x01, 0x08, 0x08])] }.Build());

        var output = new InMemoryAssemblyOutput();
        var diagnostics = new Compilation(
            SourceText.From("func Main() { Thing.M(1, 2) }"), "program", CompilationOptions.Default with { ReferencePaths = [path] }).Compile(output);

        Assert.Empty(diagnostics);
        IlVerifier.AssertVerifies([.. output.Image], path);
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
    public void ErrorFoundWhileEmitting_KeepsTheWarningsFoundBefore()
    {
        // Only emission looks for String.Concat, which this System.Runtime.dll does not have.
        var path = Path.Combine(TestReferences.CopyPackTo(_directory.FullPath), "System.Runtime.dll");
        var types = TypeSymbol.BuiltInTypes.Where(static type => type.HasValue).Select(CoreTypes.GetMetadataName);
        File.WriteAllBytes(path, new TestAssembly("System.Runtime")
        {
            Types =
            [
                .. types,
                ("System", "Convert"),
                ("System", "Exception"),
                ("System", "HashCode"),
                ("System", "IEquatable`1"),
                ("System", "IFormatProvider"),
                ("System", "IFormattable"),
                ("System", "NullReferenceException"),
                ("System", "Nullable`1"),
                ("System", "ValueType"),
                ("System.Diagnostics.CodeAnalysis", "DoesNotReturnAttribute"),
                ("System.Globalization", "CultureInfo"),
                ("System.Reflection", "AssemblyMetadataAttribute"),
                ("System.Runtime.CompilerServices", "CompilerGeneratedAttribute"),
                ("System.Runtime.CompilerServices", "IsReadOnlyAttribute"),
                ("System.Runtime.CompilerServices", "NullableAttribute"),
                ("System.Runtime.CompilerServices", "NullableContextAttribute"),
                ("System.Runtime.CompilerServices", "PreserveBaseOverridesAttribute"),
                ("System.Runtime.CompilerServices", "RuntimeCompatibilityAttribute"),
                ("System.Runtime.ExceptionServices", "ExceptionDispatchInfo"),
                ("System.Runtime.InteropServices", "InAttribute"),
            ],
        }.Build());

        var errors = CompileWithErrors("func Main() { let s = \"a\" + \"b\"; return; Print(\"c\") }", Isolated);

        Assert.Equal(["SILK2063", "SILK2032"], errors.Select(error => error[..8]));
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
    public void Reference_HasTheVersionCultureAndTokenOfTheReferenceAssembly()
    {
        // A culture that does not exist, and a key that is not a real one, are recorded as they are.
        var console = new TestAssembly("System.Console")
        {
            Version = new Version(1, 2, 3, 4),
            Culture = "no-such-culture!",
            PublicKey = [1, 2, 3],
            Types = [("System", "Console")],
            Methods = [("WriteLine", [0x00, 0x01, 0x01, 0x0e])], // void WriteLine(string)
        };
        File.WriteAllBytes(Path.Combine(TestReferences.CopyPackTo(_directory.FullPath), "System.Console.dll"), console.Build());

        using var pe = new PEReader(CompileUnverified(HelloWorld, Isolated));
        var reader = pe.GetMetadataReader();
        var reference = reader.AssemblyReferences.Select(reader.GetAssemblyReference).Single(r => reader.GetString(r.Name) == "System.Console");

        Assert.Equal(new Version(1, 2, 3, 4), reference.Version);
        Assert.Equal("no-such-culture!", reader.GetString(reference.Culture));
        Assert.Equal(SHA1.HashData([1, 2, 3])[^8..].Reverse(), reader.GetBlobBytes(reference.PublicKeyOrToken));
        Assert.Equal((AssemblyFlags)0, reference.Flags);
    }

    [Fact]
    public void OnlyTheAssembliesOfTheTypesUsed_AreReferenced()
    {
        var extra = _directory.Combine("Lib.dll");
        File.WriteAllBytes(extra, Lib.Build());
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
