using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// What the errors about changing a value that may be null advise. The integration tests <c>NullableChangeTests</c> follow the advice.
/// </summary>
public sealed class BinderNullableChangeTests
{
    private const string Declarations = """
        struct Inner(var M: Int) { mutating func Up() { M += 1 }; func Show(): Int = M }
        struct Counter(var Count: Int, var In: Inner, var Maybe: Inner?, var Box: W?, let Fixed: Int) {
            mutating func Up() { Count += 1 }; func Show(): Int = Count
            mutating func Mix() { }; func Mix(n: Int) { }
            var Shared: Int get() = 1 set(value) { Print(value) }
        }
        class W(var Pos: Counter?, let Set: Counter?, var Next: W?, var Total: Int?, var Text: String?, var Small: UInt8?, var N: Int) {
            var Closed: Counter? = null
                private set
            func Get(): Counter? = Pos; func Self(n: Int): W = self
        }
        class Narrow(var A: Int8, var B: Int16, var C: UInt8, var D: UInt16, var E: Int, var F: UInt32, var G: Long, var H: Float, var I: Double)
        func I(): Int = 0
        func F(w: W, v: W?, k: Narrow?, p: Counter?, any: Any?, n: Int?, b: Bool) {
        """;

    private const int Line = 15;

    private static void AssertErrorsIn(string statement, params string[] expected)
        => AssertErrors($"{Declarations}\n{statement} }}\nfunc Main() {{ }}", expected);

    /// <summary>
    /// Gets the notes of each error in <paramref name="statement"/>.
    /// </summary>
    private static IEnumerable<string[]> NotesIn(string statement)
    {
        var (_, diagnostics, text) = Analyze($"{Declarations}\n{statement}\n}}\nfunc Main() {{ }}");
        return diagnostics.Select(diagnostic => diagnostic.Notes.Select(note =>
        {
            var (line, column) = text.GetLineAndColumn(note.Span.Start);
            return $"{line}:{column}: {note.Message}";
        }).ToArray());
    }

    private static string Increment(int column, string @operator, string advice)
        => $"SILK2359 {Line}:{column}: '{@operator}' cannot be applied to a safe call; {advice}";

    [Theory]
    [InlineData("k?.A++", 5, "++", "check for null first")]
    [InlineData("--k?.B", 1, "--", "check for null first")]
    [InlineData("k?.C++", 5, "++", "check for null first")]
    [InlineData("k?.D--", 5, "--", "check for null first")]
    [InlineData("k?.E++", 5, "++", "use '+= 1'")]
    [InlineData("k?.F--", 5, "--", "use '-= 1'")]
    [InlineData("k?.G++", 5, "++", "use '+= 1'")]
    [InlineData("k?.H++", 5, "++", "use '+= 1'")]
    [InlineData("k?.I++", 5, "++", "use '+= 1'")]
    [InlineData("if b { k?.E++ }", 12, "++", "use '+= 1'")]
    [InlineData("when { b -> k?.E++; else -> { } }", 17, "++", "use '+= 1'")]
    // An assignment is no expression.
    [InlineData("let x = k?.E++", 13, "++", "check for null first")]
    [InlineData("let x = b ? --k?.E : null", 13, "--", "check for null first")]
    [InlineData("Print(k?.E++ ?? 0)", 11, "++", "check for null first")]
    [InlineData("(k?.E++)", 6, "++", "check for null first")]
    public void IncrementOfASafeCall_SaysWhatWorksThere(string statement, int column, string @operator, string advice)
        => AssertErrorsIn(statement, Increment(column, @operator, advice));

    [Fact]
    public void IncrementOfASafeCall_AsABody_IsUsedAsAValue()
        => AssertErrors("class A(var N: Int)\nfunc F(a: A?) = a?.N++\nfunc G(a: A?): Int? { return a?.N++ }\nfunc Main() { }",
            "SILK2359 2:21: '++' cannot be applied to a safe call; check for null first",
            "SILK2359 3:34: '++' cannot be applied to a safe call; check for null first");

    /// <summary>
    /// The struct in a nullable value is copied. The copy is assigned back only where the value can be assigned.
    /// </summary>
    [Theory]
    [InlineData("var c: Counter? = p; c?.Count = 5", 22, "c", true)]
    [InlineData("var c: Counter? = p; c!!.Up()", 22, "c", true)]
    [InlineData("w.Pos?.Count = 5", 1, "w.Pos", true)]
    [InlineData("w.Pos!!.Count++", 1, "w.Pos", true)]
    [InlineData("(w.Pos)?.Up()", 2, "w.Pos", true)]
    [InlineData("v?.Next?.Pos?.Count = 5", 1, "v?.Next?.Pos", true)]
    [InlineData("w.Self(1).Pos?.Count = 5", 1, "w.Self(1).Pos", true)]
    [InlineData("p?.Count = 5", 1, "p", false, true)]
    [InlineData("p!!.Up()", 1, "p", false, true)]
    [InlineData("let c = p; c?.Count = 5", 12, "c", false, true)]
    [InlineData("w.Set?.Count = 5", 1, "w.Set", false, true)]
    [InlineData("w.Closed?.Count = 5", 1, "w.Closed", false)]
    [InlineData("w.Get()?.Count = 5", 1, "w.Get()", false)]
    [InlineData("(any as? Counter)?.Count = 5", 2, "any as? Counter", false)]
    [InlineData("(any as Counter?)!!.Up()", 2, "any as Counter?", false)]
    [InlineData("if any is Counter? { any?.Count = 5 }", 22, "any", false, true)]
    [InlineData("if any is Counter? { any.Count = 5 }", 22, "any", false, true)]
    [InlineData("(w.Pos ?? p)?.Up()", 2, "w.Pos ?? p", false)]
    // Without a safe call or '!!', which would not help.
    [InlineData("w.Pos.Count = 3", 1, "w.Pos", true)]
    [InlineData("if w.Pos != null { w.Pos.Count = 3 }", 20, "w.Pos", true)]
    [InlineData("var c: Counter? = p; if c != null { c.Count = 3 }", 37, "c", true)]
    [InlineData("w.Pos.Count += 3", 1, "w.Pos", true)]
    [InlineData("w.Pos.Count++", 1, "w.Pos", true)]
    [InlineData("w.Pos.Up()", 1, "w.Pos", true)]
    [InlineData("w.Pos.In.M = 3", 1, "w.Pos", true)]
    [InlineData("w.Pos.In.Up()", 1, "w.Pos", true)]
    [InlineData("w.Pos.Maybe.M = 3", 1, "w.Pos", true)]
    [InlineData("w.Pos.Maybe?.M = 3", 1, "w.Pos", true)]
    [InlineData("w.Pos.Maybe!!.M = 3", 1, "w.Pos", true)]
    [InlineData("(w.Pos.Maybe!!).M++", 2, "w.Pos", true)]
    [InlineData("w.Pos.Maybe!!.Up()", 1, "w.Pos", true)]
    [InlineData("var c: Counter? = p; if c != null { c.Maybe!!.M = 3 }", 37, "c", true)]
    [InlineData("v?.Pos.Count = 3", 1, "v?.Pos", true)]
    [InlineData("p.Count = 3", 1, "p", false, true)]
    [InlineData("w.Get().Up()", 1, "w.Get()", false)]
    // The value that is copied and assigned back is the first one that is nullable.
    [InlineData("var c: Counter? = p; c?.Maybe?.M = 3", 22, "c", true)]
    [InlineData("var c: Counter? = p; c?.In.M = 3", 22, "c", true)]
    [InlineData("w.Pos!!.Maybe!!.M = 3", 1, "w.Pos", true)]
    [InlineData("p?.Maybe?.Up()", 1, "p", false, true)]
    public void StructInANullable_IsCopied(string statement, int column, string value, bool isAssignedBack, bool isChecked = false)
        => AssertErrorsIn(statement, $"SILK2360 {Line}:{column}: Cannot change '{value}' in place because its type 'Counter?' is nullable; "
            + $"copy its value to a 'var' with '!!'{(isAssignedBack ? ", change the copy and assign it back" : isChecked ? " or after a null check, and change the copy" : ", and change the copy")}");

    /// <summary>
    /// A safe call is never smart-cast, also where its <c>?</c> is not needed.
    /// </summary>
    [Fact]
    public void SafeCallThatIsNotNeeded_IsNotCheckedForNull()
        => AssertErrorsBesideWarnings($"{Declarations}\nif v != null {{ v?.Set?.Count = 5 }} }}\nfunc Main() {{ }}",
            $"SILK2360 {Line}:16: Cannot change 'v?.Set' in place because its type 'Counter?' is nullable; copy its value to a 'var' with '!!', and change the copy");

    /// <summary>
    /// A <c>?.</c> would not help, so the error doesn't suggest one.
    /// </summary>
    [Fact]
    public void StructInANullable_IsCopied_BesideABrokenOverload()
        => AssertErrors("struct S { var X: Int = 1; mutating func M() { X = 2 }; mutating func M(n: Nope) { } }\nfunc T(s: S?) { s.M() }\nfunc Main() { }",
            "SILK2014 1:76: The type 'Nope' could not be found",
            "SILK2360 2:17: Cannot change 's' in place because its type 'S?' is nullable; copy its value to a 'var' with '!!' or after a null check, and change the copy");

    /// <summary>
    /// A <c>?.</c> helps where no struct changes, or where the error is another one.
    /// </summary>
    [Theory]
    [InlineData("w.Pos.Show()", 1, "Show")]
    [InlineData("w.Pos.Mix(1)", 1, "Mix")]
    [InlineData("w.Pos.Box!!.N = 3", 1, "Box")]
    [InlineData("w.Pos.Maybe!!.Show()", 1, "Maybe")]
    [InlineData("w.Pos.Box.Pos.Count = 3", 1, "Box")]
    [InlineData("w.Pos.Shared = 3", 1, "Shared")]
    [InlineData("w.Self(w.Pos.Count).N = 3", 8, "Count")]
    [InlineData("w.Next.N = 3", 1, "N", "W?", "Next")]
    [InlineData("w.Next.Pos.Count = 3", 1, "Pos", "W?", "Next")]
    public void MemberOfANullable_ThatChangesNoStruct_IsUsedSafely(string statement, int column, string member, string type = "Counter?", string owner = "Pos")
        => AssertErrorsIn(statement, $"SILK2351 {Line}:{column + owner.Length + 3}: Cannot use '{member}' on a value of type '{type}' because it may be null; "
            + $"use '?.', '!!' or copy it into a 'let' local and check the copy\n{Line}:{column}: '{owner}' is declared with 'var'");

    /// <summary>
    /// A member that does not exist is not one that is changed.
    /// </summary>
    [Theory]
    [InlineData("w.Pos.Missing = 3", "Missing")]
    [InlineData("w.Pos.Missing++", "Missing")]
    [InlineData("w.Pos.Missing()", "Missing")]
    [InlineData("w.Pos.Value.Count = 3", "Value", "use '!!' to get the value")]
    public void MissingMember_IsReportedAsMissing(string statement, string member, string? note = null)
        => AssertErrorsIn(statement, $"SILK2065 {Line}:7: The type 'Counter' has no member named '{member}'{(note is null ? "" : $"\n{Line}:1: {note}")}");

    /// <summary>
    /// Where only an expression can be written, there is no place for a copy.
    /// </summary>
    [Fact]
    public void StructInANullable_WhereNoLocalCanBeDeclared_HasNoAdvice()
        => AssertErrors("""
            struct S(var N: Int) { mutating func Up(): Int { N += 1; return N } }
            open class A(let P: S?) { let X: Int = P!!.Up(); let Y: Int = P.Up() }
            class B(q: S?) : A(S(q!!.Up()))
            func Main() { }
            """,
            "SILK2360 2:40: Cannot change 'P' in place because its type 'S?' is nullable",
            "SILK2360 2:63: Cannot change 'P' in place because its type 'S?' is nullable",
            "SILK2360 3:22: Cannot change 'q' in place because its type 'S?' is nullable");

    [Theory]
    [InlineData("w.Total += 1", "Int?")]
    [InlineData("w.Text += \"x\"", "String?")]
    [InlineData("v?.Total++", "Int?")]
    [InlineData("let x = --w.Total", "Int?", 11)]
    // A check for null does not change the type of the target.
    [InlineData("var t = n; if t != null { /**/ t += 1 }", "Int?", 32)]
    public void NullableTarget_NeedsAPlainAssignment(string statement, string type, int column = 1)
        => Assert.Equal([[$"{Line}:{column}: '{type}' may be null; use '=' with '??' or '!!' instead"]], NotesIn(statement));

    [Fact]
    public void ValueOfACompoundAssignment_KeepsItsNote()
    {
        Assert.Equal([[$"{Line}:8: 'Int?' may be null; use '??', '!!' or check for null first"]], NotesIn("w.N += n"));
        Assert.Equal(
            [[
                $"{Line}:1: 'Int?' may be null; use '=' with '??' or '!!' instead",
                $"{Line}:12: 'Int?' may be null; use '??', '!!' or check for null first",
            ]],
            NotesIn("w.Total += n"));
        // A 'String' and a value that may be null can be joined.
        Assert.Equal([[$"{Line}:1: 'String?' may be null; use '=' with '??' or '!!' instead"]], NotesIn("w.Text += n"));
    }
}
