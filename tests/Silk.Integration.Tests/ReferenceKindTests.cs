using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// A method of a C# class implements one of an interface only if their parameters pass a variable in the same way: <c>ref</c>,
/// <c>out</c>, or <c>in</c> and <c>ref readonly</c> (rule 4.10.3). .NET does not tell the first two apart.
/// </summary>
public sealed class ReferenceKindTests
{
    /// <summary>
    /// The error is that of a class without such a method (rule 10.5.4), also for an interface with a body, which .NET would replace.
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
    public void OverrideWithAMoreDerivedType_IsThatOfTheMethodWithTheSameKindOfReference()
        => AssertDiagnostics(
            WithLibrary,
            "class C : GappedMaker(), IOutMaker\nfunc Main() { }",
            "SILK2226 1:26: 'C' cannot implement 'IOutMaker.Make' because Silk cannot declare 'out' parameters yet");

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
}
