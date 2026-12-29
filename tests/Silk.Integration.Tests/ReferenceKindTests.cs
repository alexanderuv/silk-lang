using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Silk.Compiler;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// A method of a C# class implements one of an interface only if their parameters pass a variable in the same way: <c>ref</c>,
/// <c>out</c>, or <c>in</c> and <c>ref readonly</c>. .NET does not tell the first two apart.
/// </summary>
public sealed class ReferenceKindTests
{
    /// <summary>
    /// The error is that of a class without such a method, also for an interface with a body, which .NET would replace.
    /// </summary>
    [Theory]
    [InlineData("RefProbe(), IOutProbe", "IOutProbe", "out")]
    [InlineData("OutProbe(), IRefProbe", "IRefProbe", "ref")]
    [InlineData("RefProbe(), IInProbe", "IInProbe", "in")]
    [InlineData("OutProbe(), IReadOnlyProbe", "IReadOnlyProbe", "in")]
    [InlineData("InProbe(), IRefProbe", "IRefProbe", "ref")]
    [InlineData("ReadOnlyProbe(), IOutProbe", "IOutProbe", "out")]
    [InlineData("RefProbe(), IDefaultOutProbe", "IDefaultOutProbe", "out")]
    [InlineData("OutProbe(), IDefaultRefProbe", "IDefaultRefProbe", "ref")]
    [InlineData("RefProbe(), IOutProbeWithBody", "IOutProbe", "out")]
    [InlineData("OverridingRefProbe(), IOutProbe", "IOutProbe", "out")]
    [InlineData("TextRefProbe(), IOutProbe", "IOutProbe", "out")]
    // The method that fits is not the one that .NET would run.
    [InlineData("OutOverRefProbe(), IRefProbe", "IRefProbe", "ref")]
    [InlineData("TextRefOrOutProbe(), IRefProbe", "IRefProbe", "ref")]
    [InlineData("TextRefOverRefOrOutProbe(), IRefProbe", "IRefProbe", "ref")]
    [InlineData("TextOutThenRefProbe(), IRefProbe", "IRefProbe", "ref")]
    [InlineData("TextRefOverBothProbe(), IOutProbe", "IOutProbe", "out")]
    // The one that .NET runs sets the text to null.
    [InlineData("TextRefOrGappedOutProbe(), IOutProbe", "IOutProbe", "out")]
    [InlineData("TextOutOverGappedProbe(), IOutProbe", "IOutProbe", "out")]
    // What a C# class implements for one interface says nothing about another.
    [InlineData("ExplicitOutProbe(), IDefaultOutProbe", "IDefaultOutProbe", "out")]
    [InlineData("ListedOutProbe(), IOutProbe", "IOutProbe", "out")]
    public void MethodWithAnotherKindOfReference_DoesNotImplementTheMember(string supertypes, string declaring, string keyword)
        => AssertDiagnostics(
            WithLibrary,
            $"class C : {supertypes}\nfunc Main() {{ }}",
            $"SILK2226 1:{"class C : ".Length + supertypes.IndexOf(' ') + 2}: 'C' cannot implement '{declaring}.Probe' because Silk cannot declare '{keyword}' parameters yet");

    /// <summary>
    /// An override that returns a more derived type decides about null for the method that it overrides, and for no other.
    /// </summary>
    [Fact]
    public Task OverrideWithAMoreDerivedType_IsThatOfTheMethodWithTheSameKindOfReference()
        => AssertRunsAsync("import System\nclass C : FullMaker(), IOutMaker\nfunc Main() { Print(Probes.Run(C() as IOutMaker)) }", "FullMaker\n", WithLibrary);

    /// <summary>
    /// Only the class that lists the interface is reported, also where a class or an interface of the program is in between.
    /// </summary>
    [Theory]
    [InlineData("open class B : RefProbe(); class C : B(), IOutProbe", "SILK2226 1:43: 'C' cannot implement 'IOutProbe.Probe' because Silk cannot declare 'out' parameters yet")]
    [InlineData("abstract class B : RefProbe(), IOutProbe; class C : B()", "SILK2226 1:32: 'B' cannot implement 'IOutProbe.Probe' because Silk cannot declare 'out' parameters yet")]
    [InlineData("open class B : RefProbe(), IDefaultOutProbe; class C : B(), IDefaultOutProbe", "SILK2226 1:28: 'B' cannot implement 'IDefaultOutProbe.Probe' because Silk cannot declare 'out' parameters yet")]
    [InlineData("interface I : IDefaultOutProbe; class C : RefProbe(), I", "SILK2226 1:55: 'C' cannot implement 'IDefaultOutProbe.Probe' because Silk cannot declare 'out' parameters yet")]
    public void MethodWithAnotherKindOfReference_IsReportedOnce(string declarations, string expected)
        => AssertDiagnostics(WithLibrary, $"{declarations}\nfunc Main() {{ }}", expected);

    /// <summary>
    /// The members of two interfaces that differ in the kind of reference are two members, each with a body of its own, wherever the
    /// type that has both is declared.
    /// </summary>
    [Fact]
    public async Task MembersOfTwoInterfacesWithAnotherKindOfReference_AreTwo()
    {
        const string types = """
            public interface Both : IDefaultOutProbe, IDefaultRefProbe
            public open class Class : IDefaultRefProbe, IDefaultOutProbe
            public struct Struct : IDefaultOutProbe, IDefaultRefProbe
            """;
        const string program = """
            class C : Both
            class D : Class(), IDefaultOutProbe
            func Main() {
                Print(Probes.Run(C() as IDefaultOutProbe))
                Print(Probes.Run(C() as IDefaultRefProbe))
                Print(Probes.Run(D() as IDefaultOutProbe))
                Print(Probes.Run(D() as IDefaultRefProbe))
                Print(Probes.Run(Struct() as IDefaultRefProbe))
            }
            """;
        const string expected = "IDefaultOutProbe\nIDefaultRefProbe\nIDefaultOutProbe\nIDefaultRefProbe\nIDefaultRefProbe\n";

        await AssertRunsAsync($"import System\n{types}\n{program}", expected, WithLibrary);

        using var ofSilk = new SilkLibrary("Lib", $"import System\n{types}\nfunc Main() {{ }}", WithLibrary);
        await AssertRunsAsync($"import System\n{program}", expected, ofSilk.Options);

        using var ofAnother = SilkLibrary.OfAnotherLanguage("Lib", $"import System\n{types}\nfunc Main() {{ }}", WithLibrary);
        await AssertRunsAsync($"import System\n{program}", expected, ofAnother.Options);
    }

    /// <summary>
    /// A call could mean either of the two, whether the interfaces declare them or only give them a body.
    /// </summary>
    [Theory]
    [InlineData("IDefaultRefProbe, IDefaultOutProbe", "IDefaultRefProbe")]
    [InlineData("IRefProbeWithBody, IOutProbeWithBody", "IRefProbe")]
    public void CallOfMembersWithAnotherKindOfReference_IsAmbiguous(string supertypes, string declaring)
        => AssertDiagnostics(
            WithLibrary,
            $"interface Both : {supertypes}\nfunc Use(both: Both): String {{ var x = \"\"; return both.Probe(&x) }}\nfunc Main() {{ }}",
            $"SILK2056 2:56: The call to '{declaring}.Probe' is ambiguous between 2 overloads");

    /// <summary>
    /// A method that takes the variable as <c>in</c> does not hide the abstract one that takes it as <c>ref</c>, so an override of that
    /// one further in leaves nothing to implement.
    /// </summary>
    [Fact]
    public Task AbstractMethodBehindOneWithAnotherKindOfReference_IsOverridden()
        => AssertRunsAsync("import System\nclass C : RefOverInProbe()\nfunc Main() { var x = \"\"; Print(C().Probe(&x)) }", "ref\n", WithLibrary);

    /// <summary>
    /// One that passes the variable in the same way does implement the member, and <c>in</c> and <c>ref readonly</c> are the same.
    /// The body of an interface stays where .NET does not replace it, and a C# class keeps what it has for its own interfaces.
    /// </summary>
    [Fact]
    public Task MethodWithTheSameKindOfReference_ImplementsTheMember() => AssertRunsAsync("""
        import System
        class Ref : RefProbe(), IRefProbe, IDefaultInProbe
        class Out : OutProbe(), IOutProbe, IDefaultOutProbe
        class In : InProbe(), IInProbe, IReadOnlyProbe, IDefaultInProbe, IDefaultOutProbe
        class ReadOnly : ReadOnlyProbe(), IInProbe, IReadOnlyProbe
        class PlainRef : PlainRefProbe(), IDefaultOutProbe
        class OutOverRef : OutOverRefProbe(), IOutProbe
        class RefOrOut : TextRefOrOutProbe(), IOutProbe
        class RefOverRefOrOut : TextRefOverRefOrOutProbe(), IOutProbe
        class OutThenRef : TextOutThenRefProbe(), IOutProbe
        class RefOverBoth : TextRefOverBothProbe(), IRefProbe
        class GappedRefOrOut : GappedTextRefOrOutProbe(), IOutProbe
        class Explicit : ExplicitOutProbe(), IOutProbe, IRefProbe
        class Listed : ListedOutProbe(), IDefaultOutProbe, IRefProbe
        func Main() {
            Print("${Probes.Run(Ref() as IRefProbe)} ${Probes.Run(Ref() as IDefaultInProbe)}")
            Print("${Probes.Run(Out() as IOutProbe)} ${Probes.Run(Out() as IDefaultOutProbe)}")
            Print("${Probes.Run(In() as IInProbe)} ${Probes.Run(In() as IReadOnlyProbe)} ${Probes.Run(In() as IDefaultInProbe)} ${Probes.Run(In() as IDefaultOutProbe)}")
            Print("${Probes.Run(ReadOnly() as IInProbe)} ${Probes.Run(ReadOnly() as IReadOnlyProbe)}")
            Print(Probes.Run(PlainRef() as IDefaultOutProbe))
            Print(Probes.Run(OutOverRef() as IOutProbe))
            Print("${Probes.Run(RefOrOut() as IOutProbe)} ${Probes.Run(RefOverRefOrOut() as IOutProbe)}")
            Print("${Probes.Run(OutThenRef() as IOutProbe)} ${Probes.Run(GappedRefOrOut() as IOutProbe)}")
            Print(Probes.Run(RefOverBoth() as IRefProbe))
            Print("${Probes.Run(Explicit() as IOutProbe)} ${Probes.Run(Explicit() as IRefProbe)}")
            Print("${Probes.Run(Listed() as IDefaultOutProbe)} ${Probes.Run(Listed() as IRefProbe)}")
        }
        """, """
        RefProbe IDefaultInProbe
        OutProbe OutProbe
        InProbe InProbe InProbe IDefaultOutProbe
        ReadOnlyProbe ReadOnlyProbe
        IDefaultOutProbe
        OutOverRefProbe
        RefOrOutProbe.out RefOrOutProbe.out
        OutThenRefProbe.out RefOrOutProbe.out
        RefOverBothProbe.ref
        ExplicitOutProbe RefProbe
        ListedOutProbe ListedOutProbe

        """, WithLibrary);

    /// <summary>
    /// An override in F# does not have to say that its parameter is <c>out</c>. It still overrides a method with an <c>out</c> one.
    /// </summary>
    [Fact]
    public async Task OverrideThatDoesNotSayOut_ImplementsTheMemberLikeTheMethodItOverrides()
    {
        using var directory = new TemporaryDirectory();
        // The tests have the library already, so the changed copy has another name.
        var library = File.ReadAllBytes(typeof(OverridingOutProbe).Assembly.Location);
        "\0Moss"u8.CopyTo(library.AsSpan(library.AsSpan().IndexOf("\0Silk.TestLibrary\0"u8)));
        ClearOut(library, nameof(OverridingOutProbe));
        var path = directory.Combine("Moss.TestLibrary.dll");
        File.WriteAllBytes(path, library);
        var options = CompilationOptions.Default with { ReferencePaths = [path] };

        await AssertRunsAsync(
            "import System\nclass C : OverridingOutProbe(), IOutProbe\nfunc Main() { Print(Probes.Run(C() as IOutProbe)) }", "OverridingOutProbe\n", options);
        AssertDiagnostics(
            options,
            "import System\nclass C : OverridingOutProbe(), IRefProbe\nfunc Main() { }",
            "SILK2226 2:33: 'C' cannot implement 'IRefProbe.Probe' because Silk cannot declare 'ref' parameters yet");
    }

    /// <summary>
    /// Removes the flag for <c>out</c> from the parameters of the methods of class <paramref name="name"/> in <paramref name="library"/>.
    /// </summary>
    private static void ClearOut(byte[] library, string name)
    {
        using var assembly = new PEReader(new MemoryStream(library, writable: false));
        var reader = assembly.GetMetadataReader();
        var table = assembly.PEHeaders.MetadataStartOffset + reader.GetTableMetadataOffset(TableIndex.Param);
        var type = reader.TypeDefinitions.Select(reader.GetTypeDefinition).Single(type => reader.StringComparer.Equals(type.Name, name));
        foreach (var parameter in type.GetMethods().SelectMany(method => reader.GetMethodDefinition(method).GetParameters()))
        {
            // The flags are the first column.
            var row = library.AsSpan(table + (reader.GetTableRowSize(TableIndex.Param) * (MetadataTokens.GetRowNumber(parameter) - 1)));
            BinaryPrimitives.WriteUInt16LittleEndian(row, (ushort)(reader.GetParameter(parameter).Attributes & ~ParameterAttributes.Out));
        }
    }
}
