using System.Globalization;
using Silk.Compiler;
using Silk.Compiler.Text;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Uses of .NET types and members marked <c>[Obsolete]</c> or <c>[Experimental]</c>.
/// </summary>
public sealed class UsageAttributeTests
{
    /// <summary>
    /// Asserts that a <c>Main</c> of <paramref name="body"/>, which starts on line 2, compiles
    /// with exactly the warnings <paramref name="expected"/> and prints <paramref name="output"/>.
    /// </summary>
    private static Task AssertWarnsAndRunsAsync(string body, string output, params string[] expected)
        => AssertProgramWarnsAndRunsAsync($"func Main() {{\n{body}\n}}", output, expected);

    private static async Task AssertProgramWarnsAndRunsAsync(string source, string output, params string[] expected)
    {
        var text = SourceText.From(source);
        var diagnostics = new Compilation(text, "program", WithLibrary).Compile(new InMemoryAssemblyOutput());
        Assert.False(diagnostics.HasErrors);
        Assert.Equal(expected, diagnostics.Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return string.Create(CultureInfo.InvariantCulture, $"{diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}");
        }));
        await AssertRunsAsync(source, output, WithLibrary);
    }

    [Fact]
    public Task ObsoleteMember_IsAWarningWithItsMessage() => AssertWarnsAndRunsAsync("""
        Print(String.Copy("a"))
        Print(Dated.Silent() + Dated.Old())
        Dated(1)
        """, "a\n3\n",
        "SILK2076 2:14: 'Copy' is obsolete: This API should not be used to create mutable strings. See https://go.microsoft.com/fwlink/?linkid=2084035 for alternatives.",
        "SILK2076 3:13: 'Silent' is obsolete",
        "SILK2076 3:30: 'Old' is obsolete: Use Silent.",
        "SILK2076 4:1: 'Dated' is obsolete: Use the other one.");

    [Fact]
    public Task ObsoleteType_IsAWarningWhereverItIsNamed() => AssertWarnsAndRunsAsync("""
        let box: System.OldBox = OldBox()
        Print(box.Number())
        Print(System.OldBox.Create().Number())
        """, "5\n5\n",
        "SILK2076 2:17: 'OldBox' is obsolete: Use Dated.",
        "SILK2076 2:26: 'OldBox' is obsolete: Use Dated.",
        "SILK2076 4:14: 'OldBox' is obsolete: Use Dated.");

    [Fact]
    public Task ObsoleteInterface_IsAWarningInAHeader() => AssertProgramWarnsAndRunsAsync("""
        class A : System.IOldGauge
        interface B : System.IOldGauge
        func Main() { Print(A().Read()) }
        """, "old\n",
        "SILK2076 1:18: 'IOldGauge' is obsolete: use IGauge",
        "SILK2076 2:22: 'IOldGauge' is obsolete: use IGauge");

    [Fact]
    public Task ObsoleteType_IsNotNamedByAValueOfItsName() => AssertWarnsAndRunsAsync("""
        let OldBox = OldBox()
        Print(OldBox.Number())
        Print(OldBox.Create().Number())
        """, "5\n5\n",
        "SILK2076 2:14: 'OldBox' is obsolete: Use Dated.",
        "SILK2076 4:7: 'OldBox' is obsolete: Use Dated.");

    [Fact]
    public Task FieldPassedByReference_IsReportedOnce() => AssertWarnsAndRunsAsync(
        "Print(ByReference.Add(&ByReference().Old, 1))", "1\n", "SILK2076 2:38: 'Old' is obsolete: Use Field.");

    [Fact]
    public Task SetterThatStoresAStructBack_IsReportedOncePerUse() => AssertWarnsAndRunsAsync("""
        let p = Pane("p")
        p.Old.X = 1
        p.Old.X++
        ByReference.Marshalled(&p.Old.X)
        p.Older.X = 1
        Print(p.Old.X + p.Older.X)
        """, "4\n",
        "SILK2076 3:3: 'Old' is obsolete: Do not set it.",
        "SILK2076 4:3: 'Old' is obsolete: Do not set it.",
        "SILK2076 5:27: 'Old' is obsolete: Do not set it.",
        "SILK2076 6:3: 'Older' is obsolete: Use Area.",
        "SILK2076 7:19: 'Older' is obsolete: Use Area.");

    [Fact]
    public Task PropertyOrField_IsReportedOncePerUse_WithItsAccessors() => AssertWarnsAndRunsAsync("""
        let traced = Traced()
        traced.Old = Constants.Old
        traced.Old += 1
        traced.OldSetter = traced.OldSetter
        traced.OldSetter++
        Traced.New = traced.OldSetter
        Print(traced.Old + Traced.New)
        """, "3\n",
        "SILK2076 3:8: 'Old' is obsolete: Use Value.",
        "SILK2076 3:24: 'Old' is obsolete",
        "SILK2076 4:8: 'Old' is obsolete: Use Value.",
        "SILK2076 5:8: 'OldSetter' is obsolete: Do not set it.",
        "SILK2076 6:8: 'OldSetter' is obsolete: Do not set it.",
        "SILK2078 7:8: 'New' is experimental (LIB0004) and may change or be removed",
        "SILK2076 8:14: 'Old' is obsolete: Use Value.",
        "SILK2078 8:27: 'New' is experimental (LIB0004) and may change or be removed");

    [Fact]
    public Task Experimental_IsAWarningWithItsId() => AssertWarnsAndRunsAsync("""
        Print(Dated.New() + Trial.Number())
        """, "10\n",
        "SILK2078 2:13: 'New' is experimental (LIB0002) and may change or be removed",
        "SILK2078 2:21: 'Trial' is experimental (LIB0003) and may change or be removed");

    [Fact]
    public Task Attribute_DoesNotAffectWhichOverloadIsChosen() => AssertWarnsAndRunsAsync("""
        Print(Dated.Pick(1))
        Print(Dated.Pick(1L))
        """, "int 1\nlong 1\n",
        "SILK2076 2:13: 'Pick' is obsolete: Use the one for Long.");

    [Fact]
    public Task Warning_IsReportedOnce_WhenTheCallIsAnArgumentOfAnOverloadedOne() => AssertWarnsAndRunsAsync("""
        Print(Math.Max(if (true) { Dated.Old() } else { OldBox().Number() }, 1))
        """, "2\n",
        "SILK2076 2:34: 'Old' is obsolete: Use Silent.",
        "SILK2076 2:49: 'OldBox' is obsolete: Use Dated.");

    [Fact]
    public void ObsoleteAsAnError_FailsWithItsMessage()
    {
        AssertDiagnostics(WithLibrary, "func Main() {\nPrint(Dated.Removed() + 1)\n}", "SILK2077 2:13: 'Removed' is obsolete: Gone.");
        AssertDiagnostics(WithLibrary, "func T(s: IRemovedAndUsableSlide, n: IRemovedAndUsableSlide?) {\ns.Move(1); n.Move(1)\n}\nfunc Main() { }",
            "SILK2077 2:3: 'Move' is obsolete: Gone.",
            "SILK2077 2:14: 'Move' is obsolete: Gone.");
        AssertDiagnostics("func Main() {\nHashCode().GetHashCode()\n}",
            "SILK2077 2:12: 'GetHashCode' is obsolete: HashCode is a mutable struct and should not be compared with other HashCodes. Use ToHashCode to retrieve the computed hash code.");
    }
}
