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
    [InlineData("Print(\"Hi \" + (s || \"you\"))", "SILK2020 4:18: Operator '||' cannot be applied to operands of type 'String?' and 'String'", "Print(\"Hi \" + (s ?? \"you\"))", "Hi abc\n")]
    [InlineData("Print(s && s.Length)", "SILK2020 4:9: Operator '&&' cannot be applied to operands of type 'String?' and 'Int'", "Print(s?.Length)", "3\n")]
    [InlineData("Print(s && s.Trim().Substring(1))", "SILK2020 4:9: Operator '&&' cannot be applied to operands of type 'String?' and 'String'", "Print(s?.Trim()?.Substring(1))", "bc\n")]
    [InlineData("Print(s && s[0])", "SILK2020 4:9: Operator '&&' cannot be applied to operands of type 'String?' and 'Char'", "Print(s?[0])", "a\n")]
    [InlineData("Print(s && page.Title.Length)", "SILK2351 4:23: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first", "Print(s?.Length)", "3\n")]
    [InlineData("Print(s && s.Trimm())", "SILK2065 4:14: The type 'String' has no member named 'Trimm'", "Print(s?.Trim())", "abc\n")]
    [InlineData("Print((page.Size != null ? page.Size : 0) + 1)", "SILK2020 4:43: Operator '+' cannot be applied to operands of type 'Int?' and 'Int'", "let size = page.Size; Print((size != null ? size : 0) + 1)", "6\n")]
    [InlineData("Print(Math.Max(n == null ? 0 : page.Size, 3))", "SILK2055 4:12: No overload of 'Math.Max' accepts these arguments", "Print(Math.Max(n == null ? 0 : page.Size ?? 1, 3))", "5\n")]
    [InlineData("Print(s + n)", "SILK2020 4:9: Operator '+' cannot be applied to operands of type 'String?' and 'Int?'", "Print(s!! + n)", "abc4\n")]
    [InlineData("let t: String = n ?? (s == null ? 0 : \"unknown\"); Print(t)", "SILK2009 4:35: Cannot convert type 'Int' to 'String'", "let t: String = n ?? (s == null ? \"0\" : \"unknown\"); Print(t)", "4\n")]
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
    /// Each part of the note on an operand can be put in the place of the operand as it is, and so can a check around the statement.
    /// </summary>
    [Theory]
    [InlineData("Int?", "4", "Print(n + 1)", "1\n", "5\n")]
    [InlineData("Int?", "4", "Print(1 + n)", "1\n", "5\n")]
    [InlineData("Int?", "4", "Print(n - 1)", "-1\n", "3\n")]
    [InlineData("Int?", "4", "Print(1 - n)", "1\n", "-3\n")]
    [InlineData("Int?", "4", "Print(n * 2)", "0\n", "8\n")]
    [InlineData("Int?", "4", "Print(2 * n)", "0\n", "8\n")]
    [InlineData("Int?", "4", "Print(n / 2)", "0\n", "2\n")]
    [InlineData("Int?", "4", "Print(n % 3)", "0\n", "1\n")]
    [InlineData("Int?", "4", "Print(-n)", "0\n", "-4\n")]
    [InlineData("Int?", "4", "Print(+n)", "0\n", "4\n")]
    [InlineData("Int?", "4", "Print(2 * n + 1 < 9)", "true\n", "false\n")]
    [InlineData("Bool?", "true", "Print(!n)", "true\n", "false\n")]
    [InlineData("String?", "\"b\"", "Print(n + \"a\")", "a\n", "ba\n")]
    [InlineData("String?", "\"b\"", "Print(n + \"a\" + \"c\")", "ac\n", "bac\n")]
    [InlineData("Int8?", "4", "Print(-n)", "0\n", "-4\n")]
    [InlineData("Byte?", "4", "Print(n + 1)", "1\n", "5\n")]
    [InlineData("Int16?", "4", "Print(n + 1)", "1\n", "5\n")]
    [InlineData("UInt16?", "4", "Print(1 + n)", "1\n", "5\n")]
    [InlineData("UInt32?", "4", "Print(n * 2)", "0\n", "8\n")]
    [InlineData("Long?", "4", "Print(-n)", "0\n", "-4\n")]
    [InlineData("UInt64?", "4", "Print(n + 1)", "1\n", "5\n")]
    [InlineData("Float?", "4", "Print(1.5f + n)", "1.5\n", "5.5\n")]
    [InlineData("Double?", "4", "Print(n - 1.5)", "-1.5\n", "2.5\n")]
    [InlineData("Int?", "4", "for i in 3...n { Print(i) }", "", "3\n4\n")]
    [InlineData("Int?", "4", "for i in n..<6 { Print(i) }", "0\n1\n2\n3\n4\n5\n", "4\n5\n")]
    [InlineData("Int?", "4", "for i: Long in 3...n { Print(i) }", "", "3\n4\n")]
    [InlineData("Byte?", "4", "for i in 3...n { Print(i) }", "", "3\n4\n")]
    [InlineData("Int?", "4", "when 2 { in 0...n -> Print(1); else -> Print(2) }", "2\n", "1\n")]
    [InlineData("Int?", "4", "when 2 { in n...9 -> Print(1); else -> Print(2) }", "1\n", "2\n")]
    public async Task NoteOnAnOperand_CanBeFollowedAsItIsWritten(string type, string value, string statement, string forNull, string forValue)
    {
        var program = $"func F(n: {type}) {{\n{statement}\n}}";
        var (diagnostics, _) = CompileWithErrors($"{program}\nfunc Main() {{ }}");
        var note = Assert.Single(Assert.Single(diagnostics).Notes);
        var advice = note.Message.Split('\'');
        Assert.Equal(("n!!", $"'{type.Replace("Byte", "UInt8", StringComparison.Ordinal)}' may be null; use '{advice[3]}', 'n!!' or check for null first"), (advice[5], note.Message));

        var (coalesced, present) = (InPlace(advice[3], "Coalesced"), InPlace(advice[5], "Present"));
        await AssertRunsAsync(
            $"{coalesced}\n{present}\nfunc Checked(n: {type}) {{ if n != null {{ {statement} }} }}\nfunc Main() {{ Coalesced(null); Coalesced({value}); Present({value}); Checked(null); Checked({value}) }}",
            forNull + forValue + forValue + forValue);

        string InPlace(string operand, string name)
            => $"{program[..note.Span.Start]}{operand}{program[note.Span.End..]}".Replace("func F(", $"func {name}(", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Print(12 / n)", "'??' in parentheses", "Print(12 / (n ?? 1))", "Print(12 / n!!)", "12\n3\n3\n")]
    [InlineData("Print(-(true ? n : 1))", "'??'", "Print(-(true ? n ?? 0 : 1))", "Print(-(true ? n!! : 1))", "0\n-4\n-4\n")]
    public async Task NoteWithoutAnExample_CanBeFollowedToo(string statement, string advice, string coalesced, string present, string output)
    {
        var (diagnostics, _) = CompileWithErrors($"func F(n: Int?) {{ {statement} }}\nfunc Main() {{ }}");
        Assert.Equal($"'Int?' may be null; use {advice}, '!!' or check for null first", Assert.Single(Assert.Single(diagnostics).Notes).Message);
        await AssertRunsAsync($"func A(n: Int?) {{ {coalesced} }}\nfunc B(n: Int?) {{ {present} }}\nfunc Main() {{ A(null); A(4); B(4) }}", output);
    }

    /// <summary>
    /// What the error on a <c>??</c> beside a range says to write can take the place of the whole range (rule 5.5.7.1).
    /// </summary>
    [Theory]
    [InlineData("3...n ?? 3", "3\n", "3\n4\n")]
    [InlineData("n ?? 2..<5", "2\n3\n4\n", "4\n")]
    [InlineData("n ?? 2...n ?? 3", "2\n3\n", "4\n")]
    public async Task ErrorOnCoalescingBesideARange_CanBeFollowedAsItIsWritten(string range, string forNull, string forValue)
    {
        var (diagnostics, _) = CompileWithErrors(Program(range));
        var written = Assert.Single(diagnostics).Message.Split('\'')[^2];
        await AssertRunsAsync(Program(written), forNull + forValue);

        var (inWhen, _) = CompileWithErrors(InWhen(range));
        Assert.Equal(written, Assert.Single(inWhen).Message.Split('\'')[^2]);
        await AssertRunsAsync(InWhen(written), "true\n");

        static string Program(string range) => $"func F(n: Int?) {{ for i in {range} {{ Print(i) }} }}\nfunc Main() {{ F(null); F(4) }}";
        static string InWhen(string range) => $"func F(k: Int, n: Int?): Bool = when k {{ in {range} -> true; else -> false }}\nfunc Main() {{ Print(F(4, 4)) }}";
    }

    /// <summary>
    /// The error is the same on a value that is not null (rule 7.3.1).
    /// </summary>
    [Theory]
    [InlineData("Traced", "o.WriteOnly += 1", "SILK2086 2:3: Cannot read 'Traced.WriteOnly' because it has no getter")]
    [InlineData("Traced", "o.WriteOnly++", "SILK2086 2:3: Cannot read 'Traced.WriteOnly' because it has no getter")]
    [InlineData("Traced", "o.HiddenGetter += 1", "SILK2086 2:3: Cannot read 'Traced.HiddenGetter' because its getter is private")]
    [InlineData("Sink", "Print(o[0])", "SILK2086 2:8: Cannot read 'Sink.subscript' because it has no getter")]
    [InlineData("Sink", "o[0] += 1", "SILK2086 2:2: Cannot read 'Sink.subscript' because it has no getter")]
    [InlineData("Sink", "o[0]++", "SILK2086 2:2: Cannot read 'Sink.subscript' because it has no getter")]
    [InlineData("Sink", "Print(o.Level)", "SILK2077 2:9: 'Level' is obsolete: Gone.")]
    [InlineData("Sink", "o.Level = 1", "SILK2077 2:3: 'Level' is obsolete: Gone.")]
    [InlineData("Sink", "o.Drain()", "SILK2077 2:3: 'Drain' is obsolete: Gone.")]
    [InlineData("Order", "Int.TryParse(\"1\", &o.Me)", "SILK2084 2:22: 'Order.Me' is a method and must be called")]
    public void MemberThatIsTheProblem_IsTheErrorWithAndWithoutNull(string type, string statement, string error)
    {
        AssertDiagnostics(WithLibrary, Program($"{type}?"), error);
        AssertDiagnostics(WithLibrary, Program(type), error);

        string Program(string type) => $"func F(o: {type}) {{\n{statement}\n}}\nclass Order {{ func Me(): Int = 1 }}\nfunc Main() {{ }}";
    }

    [Theory]
    [InlineData("o.WriteOnly = 1", "SILK2351 2:3: Cannot use 'WriteOnly' on a value of type 'Traced?' because it may be null; use '?.', '!!' or check for null first", "o?.WriteOnly = 1", "write 1\n")]
    [InlineData("s[0] = 1", "SILK2352 2:1: Cannot index a value of type 'Sink?' because it may be null; use '?[', '!!' or check for null first", "s?[0] = 1", "set 0 = 1\n")]
    [InlineData("s.Fill(2)", "SILK2351 2:3: Cannot use 'Fill' on a value of type 'Sink?' because it may be null; use '?.', '!!' or check for null first", "s?.Fill(2)", "fill 2\n")]
    public async Task MemberThatCanBeUsed_IsUsedAsTheErrorSays(string statement, string error, string corrected, string output)
    {
        AssertDiagnostics(WithLibrary, Program(statement), error);
        await AssertRunsAsync(Program(corrected), output, WithLibrary);

        static string Program(string statement) => $"func F(o: Traced?, s: Sink?) {{\n{statement}\n}}\nfunc Main() {{ F(Traced(), Sink()) }}";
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

    private const string Counters = """
        interface Counted { func Inc(): Int; var N: Int; func Twice() { Inc(); Inc() } }
        struct Counter(override var N: Int) : Counted { override mutating func Inc(): Int { N += 1; return N } }
        class Holder(var C: Counted?)
        func F(h: Holder, k: Counter?) {
        var c = h.C; var a: Any = h.C!!; var v = k

        """;

    /// <summary>
    /// The object that a <c>let</c> copy holds is the same one, so a use that changes it does what it was meant to (rule 7.15.2).
    /// </summary>
    [Theory]
    [InlineData("c", "copy.Inc()", "2\n")]
    [InlineData("c", "copy.N = 5", "5\n")]
    [InlineData("c", "copy.N++", "2\n")]
    [InlineData("c", "copy.Twice()", "3\n")]
    [InlineData("h.C", "copy.Inc()", "2\n")]
    [InlineData("a", "copy.Twice()", "3\n")]
    public async Task CopyInALet_ChangesTheObject(string value, string use, string output)
    {
        var (diagnostics, _) = CompileWithErrors(Program($"if {value} is Counter {{ {use.Replace("copy", value)} }}"));
        Assert.EndsWith("; copy it into a 'let' local and check the copy", Assert.Single(Assert.Single(diagnostics).Notes).Message);
        await AssertRunsAsync(Program($"let copy = {value}; if copy is Counter {{ {use} }}"), output);

        static string Program(string statement) => $"{Counters}{statement}\nPrint(h.C?.N) }}\nfunc Main() {{ F(Holder(Counter(1)), null) }}";
    }

    /// <summary>
    /// A default that would change a copy can be called on an object that holds the struct (rule 4.4.1.2).
    /// </summary>
    [Theory]
    [InlineData("k.Twice()", "6:3", "k")]
    [InlineData("if v != null { v.Twice() }", "6:18", "v")]
    public async Task DefaultOnAStructThatMayBeNull_IsCalledThroughTheInterface(string statement, string position, string name)
    {
        AssertDiagnostics(Program(statement),
            $"SILK2285 {position}: Calling the default 'Counted.Twice' would change a copy of 'Counter', because its 'N' is 'mutating'; convert it to 'Counted?' first and use that value, as in 'let c2: Counted? = {name}'");
        await AssertRunsAsync(Program($"let c2: Counted? = {name}; c2?.Twice(); Print(c2?.N)"), "3\n");

        static string Program(string statement) => $"{Counters}{statement} }}\nfunc Main() {{ F(Holder(Counter(1)), Counter(1)) }}";
    }

    /// <summary>
    /// The members of .NET structs are like those of the program: a method, a setter and an indexer of the interface have the note, and
    /// a setter that only the struct has does not.
    /// </summary>
    [Theory]
    [InlineData("l.Use()", "copy.Use(); Print(l?.Uses)", "1\n")]
    [InlineData("l.Start = 4", "copy.Start = 4; Print(l?.Uses)", "4\n")]
    [InlineData("l[2] = \"a\"", "copy[2] = \"a\"; Print(l?[2])", "a2\n")]
    [InlineData("l[2] += \"b\"", "copy[2] += \"b\"; Print(l?[3])", "2b3\n")]
    [InlineData("l.Uses = 1", null, null)]
    public async Task MemberOfADotNetStruct_HasTheNoteIfItChangesTheObject(string use, string? corrected, string? output)
    {
        var (diagnostics, _) = CompileWithErrors(Program($"if l is Ledger {{ {use} }}"), WithLibrary);
        var notes = Assert.Single(diagnostics).Notes;
        if (corrected is null)
        {
            Assert.Empty(notes);
            return;
        }

        Assert.Equal("'l' is not smart-cast because 'l' is declared with 'var'; copy it into a 'let' local and check the copy", Assert.Single(notes).Message);
        await AssertRunsAsync(Program($"let copy = l; if copy is Ledger {{ {corrected} }}"), output!, WithLibrary);

        static string Program(string statement) => $"func Main() {{ var l: ILedger? = Ledger(); {statement} }}";
    }
}
