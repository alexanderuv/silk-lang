using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// What the errors about a value that may be null advise: each program has the error, and runs once the advice is followed. The unit
/// tests of the binder have the notes themselves.
/// </summary>
public sealed class NullAdviceTests
{
    private const string Declarations = """
        class Page(var Title: String?, var Size: Int?) { class Line(let N: Int) }
        struct Box(let N: Int, let Page: Page)
        func Show(n: Int?, s: String?, d: DateTime?, b: Box?, page: Page) {
        """;

    private static string InShow(string statement)
        => $"{Declarations}\n{statement}\n}}\nfunc Main() {{ Show(4, \"abc\", DateTime(2024, 5, 6), Box(1, Page(\"t\", 2)), Page(\"title\", 5)) }}";

    [Theory]
    [InlineData("Print(n.Value)", "SILK2065 4:9: The type 'Int' has no member named 'Value'", "Print(n!!)", "4\n")]
    [InlineData("Print(-n.Value + 1)", "SILK2065 4:10: The type 'Int' has no member named 'Value'", "Print(-n!! + 1)", "-3\n")]
    [InlineData("Print((n ?? page.Size).Value)", "SILK2065 4:24: The type 'Int' has no member named 'Value'", "Print((n ?? page.Size)!!)", "4\n")]
    [InlineData("Print(s?.Length.Value)", "SILK2065 4:17: The type 'Int' has no member named 'Value'", "Print(s?.Length!!)", "3\n")]
    [InlineData("Print(\"${page.Size.Value}\")", "SILK2065 4:20: The type 'Int' has no member named 'Value'", "Print(\"${page.Size!!}\")", "5\n")]
    [InlineData("Print(d.Value.Year)", "SILK2065 4:9: The type 'DateTime' has no member named 'Value'", "Print(d!!.Year)", "2024\n")]
    [InlineData("b.Value.Page.Size = 7; Print(b?.Page?.Size)", "SILK2065 4:3: The type 'Box' has no member named 'Value'", "b!!.Page.Size = 7; Print(b?.Page?.Size)", "7\n")]
    [InlineData("if n.HasValue { Print(n + 1) }", "SILK2065 4:6: The type 'Int' has no member named 'HasValue'", "if n != null { Print(n + 1) }", "5\n")]
    [InlineData("if n.HasValue == false { Print(0) } else { Print(n) }", "SILK2065 4:6: The type 'Int' has no member named 'HasValue'", "if n == null { Print(0) } else { Print(n) }", "4\n")]
    [InlineData("s.Length = 3; Print(s)", "SILK2085 4:3: Cannot assign to 'String.Length' because it has no setter", "Print(s?.Substring(0, 2))", "ab\n")]
    [InlineData("Print(b?.Page.Line(3).N)", "SILK2072 4:15: 'Page.Line' is static; use it through the type 'Page'", "Print(Page.Line(3).N)", "3\n")]
    [InlineData("Print(s.Empty == \"\")", "SILK2072 4:9: 'String.Empty' is static; use it through the type 'String'", "Print(String.Empty == \"\")", "true\n")]
    [InlineData("Print(d.UnixEpoch.Year)", "SILK2072 4:9: 'DateTime.UnixEpoch' is static; use it through the type 'DateTime'", "Print(DateTime.UnixEpoch.Year)", "1970\n")]
    [InlineData("Print(Math.Max(n, 3))", "SILK2055 4:12: No overload of 'Math.Max' accepts these arguments", "Print(Math.Max(n!!, 3))", "4\n")]
    [InlineData("Print(Math.Max(n, 3))", "SILK2055 4:12: No overload of 'Math.Max' accepts these arguments", "Print(Math.Max(n ?? 0, 3))", "4\n")]
    [InlineData("Print(Math.Max(n, 3))", "SILK2055 4:12: No overload of 'Math.Max' accepts these arguments", "if n != null { Print(Math.Max(n, 3)) }", "4\n")]
    [InlineData("Print(Math.Max(n, page.Size))", "SILK2055 4:12: No overload of 'Math.Max' accepts these arguments", "Print(Math.Max(n!!, page.Size!!))", "5\n")]
    [InlineData(
        "if page.Title != null { Print(page.Title.Length) }",
        "SILK2351 4:42: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first",
        "let title = page.Title; if title != null { Print(title.Length) }", "5\n")]
    [InlineData(
        "var a = s?.ToCharArray(); if a != null { Char.TryParse(\"x\", &a[0]) }; Print(a?[0])",
        "SILK2352 4:62: Cannot index a value of type 'Array<Char>?' because it may be null; use '?[', '!!' or check for null first",
        "var a = s?.ToCharArray(); let copy = a; if copy != null { Char.TryParse(\"x\", &copy[0]) }; Print(a?[0])", "x\n")]
    public async Task AdviceThatIsFollowed_GivesAProgramThatRuns(string statement, string error, string corrected, string output)
    {
        AssertDiagnostics(InShow(statement), error);
        await AssertRunsAsync(InShow(corrected), output);
    }

    /// <summary>
    /// A static method of a .NET class that hides one of its base class cannot be called on any value, whatever the arguments are, and neither can
    /// one that no program can use.
    /// </summary>
    [Theory]
    [InlineData("a.HideByStatic(\"x\")", "SILK2072 1:33: 'Announcer.HideByStatic' is static; use it through the type 'Announcer'", "Announcer.HideByStatic(\"x\")", "Announcer x\n")]
    [InlineData("a.HideByStatic(1)", "SILK2072 1:33: 'Announcer.HideByStatic' is static; use it through the type 'Announcer'", "Announcer.HideByStatic(\"x\")", "Announcer x\n")]
    [InlineData("a.Unusable(1)", "SILK2068 1:33: 'Announcer.Unusable' needs 'ref' returns, which is not yet supported by the compiler", "a?.Hide(\"x\")", "Announcer x\n")]
    [InlineData("a.Hide(\"x\")", "SILK2351 1:33: Cannot use 'Hide' on a value of type 'Announcer?' because it may be null; use '?.', '!!' or check for null first", "a?.Hide(\"x\")", "Announcer x\n")]
    public async Task AdviceForAMemberThatHidesAnother_GivesAProgramThatRuns(string value, string error, string corrected, string output)
    {
        AssertDiagnostics(WithLibrary, Program(value), error);
        await AssertRunsAsync(Program(corrected), output, WithLibrary);

        static string Program(string value) => $"func F(a: Announcer?) {{ Print({value}) }}\nfunc Main() {{ F(Announcer()) }}";
    }
}
