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
            var Vector: System.Numerics.Vector3? = null; func Get(): Counter? = Pos; func Self(n: Int): W = self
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
    [InlineData("k?.E++", 5, "++", "write 'k?.E += 1'")]
    [InlineData("k?.F--", 5, "--", "write 'k?.F -= 1'")]
    [InlineData("k?.G++", 5, "++", "write 'k?.G += 1'")]
    [InlineData("k?.H++", 5, "++", "write 'k?.H += 1'")]
    [InlineData("k?.I++", 5, "++", "write 'k?.I += 1'")]
    [InlineData("if b { k?.E++ }", 12, "++", "write 'k?.E += 1'")]
    [InlineData("when { b -> k?.E++; else -> { } }", 17, "++", "write 'k?.E += 1'")]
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
    /// A safe call is never smart-cast (rule 7.15.2), also where its <c>?</c> is not needed.
    /// </summary>
    [Fact]
    public void SafeCallThatIsNotNeeded_IsNotCheckedForNull()
        => AssertErrorsBesideWarnings($"{Declarations}\nif v != null {{ v?.Set?.Count = 5 }} }}\nfunc Main() {{ }}",
            $"SILK2360 {Line}:16: Cannot change 'v?.Set' in place because its type 'Counter?' is nullable; copy its value to a 'var' with '!!', and change the copy");

    /// <summary>
    /// A <c>?.</c> helps where no struct changes, or where the error is another one.
    /// </summary>
    [Theory]
    [InlineData("w.Pos.Show()", 7, "Show")]
    [InlineData("w.Pos.Mix(1)", 7, "Mix")]
    [InlineData("w.Pos.Box!!.N = 3", 7, "Box")]
    [InlineData("w.Pos.Maybe!!.Show()", 7, "Maybe")]
    [InlineData("w.Pos.Box.Pos.Count = 3", 7, "Box")]
    [InlineData("w.Pos.Shared = 3", 7, "Shared")]
    [InlineData("w.Self(w.Pos.Count).N = 3", 14, "Count")]
    [InlineData("w.Next.N = 3", 8, "N", "W?")]
    [InlineData("w.Next.Pos.Count = 3", 8, "Pos", "W?")]
    public void MemberOfANullable_ThatChangesNoStruct_IsUsedSafely(string statement, int column, string member, string type = "Counter?")
        => AssertErrorsIn(statement, $"SILK2351 {Line}:{column}: Cannot use '{member}' on a value of type '{type}' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy");

    /// <summary>
    /// A member that does not exist is not one that is changed. The note of <c>x.Value</c> is left out where <c>x!!</c> would be a change.
    /// </summary>
    [Theory]
    [InlineData("w.Pos.Missing = 3", 7, "Missing")]
    [InlineData("w.Pos.Missing++", 7, "Missing")]
    [InlineData("w.Pos.Missing()", 7, "Missing")]
    [InlineData("w.Pos.Value.Count = 3", 7, "Value")]
    [InlineData("w.Pos.Value.Maybe!!.M = 3", 7, "Value")]
    [InlineData("w.Pos.Value.Maybe!!.Up()", 7, "Value")]
    [InlineData("w.Pos.Value.Box!!.N = 3", 7, "Value", "w.Pos")]
    [InlineData("w.Pos.Value.Show()", 7, "Value", "w.Pos")]
    public void MissingMember_IsReportedAsMissing(string statement, int column, string member, string? value = null)
        => AssertErrorsIn(statement, $"SILK2065 {Line}:{column}: The type 'Counter' has no member named '{member}'"
            + (value is null ? "" : $"\n{Line}:1: use '!!' to get the value, as in '{value}!!'"));

    /// <summary>
    /// The note about a <c>let</c> copy is given only where the copy could be used so. A struct in a nullable value further right cannot
    /// be changed there either, whether <c>!!</c> is written or not, and nothing in parentheses can be passed with <c>&amp;</c>.
    /// </summary>
    [Theory]
    [InlineData("w.Next.Pos.Count = 3", false)]
    [InlineData("w.Next.Pos!!.Count = 3", false)]
    [InlineData("w.Next.Pos.Up()", false)]
    [InlineData("w.Next.Vector[0] = 1.0f", false)]
    [InlineData("Single.TryParse(\"1\", &w.Next.Vector.X)", false)]
    [InlineData("w.Next.Pos.Show()", true)]
    [InlineData("w.Next.Pos!!.Show()", true)]
    [InlineData("w.Next.Next.N = 3", true)]
    public void MemberOfATestedValue_IsNotedIfACopyHelps(string use, bool isNoted)
    {
        string[] notes = isNoted ? [$"{Line}:4: 'w.Next' is not smart-cast because 'Next' is declared with 'var'; copy it into a 'let' local and check the copy"] : [];
        Assert.Equal([notes], NotesIn($"if w.Next != null {{ {use} }}"));
    }

    [Fact]
    public void FieldInParentheses_IsNoVariableOfACopy()
        => Assert.Equal([[]], NotesIn("if w.Vector != null { Single.TryParse(\"1\", &(w.Vector.X)) }"));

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
    [InlineData("w.Total += 1", "Int?", "w.Total = w.Total!! + 1")]
    [InlineData("w.Total++", "Int?", "w.Total = w.Total!! + 1")]
    [InlineData("--w.Total", "Int?", "w.Total = w.Total!! - 1", 3)]
    [InlineData("w.Text += \"x\"", "String?", "w.Text = w.Text!! + \"x\"")]
    [InlineData("w.Total *= 2 + I()", "Int?", "w.Total = w.Total!! * (2 + I())")]
    [InlineData("w.Total -= -1", "Int?", "w.Total = w.Total!! - (-1)")]
    [InlineData("w.Total /= (1 + 2)", "Int?", "w.Total = w.Total!! / (1 + 2)")]
    [InlineData("w.Total += n!!", "Int?", "w.Total = w.Total!! + n!!")]
    [InlineData("w.Total %= I()", "Int?", "w.Total = w.Total!! % I()")]
    [InlineData("v?.Total += 1", "Int?", "v?.Total = v?.Total!! + 1")]
    [InlineData("v?.Total++", "Int?", "v?.Total = v?.Total!! + 1")]
    [InlineData("w.Total /* why */ += 1 // why", "Int?", "w.Total = w.Total!! + 1")]
    [InlineData("var t = n; t += 1", "Int?", "t = t!! + 1", 12)]
    [InlineData("var t = n; --t", "Int?", "t = t!! - 1", 14)]
    [InlineData("var t: UInt8? = 1; t += 1", "UInt8?", null, 20)]
    // The target would run a call twice.
    [InlineData("w.Self(1).Total += 1", "Int?", null)]
    [InlineData("(b ? w.Self(1) : w).Total -= 1", "Int?", null)]
    [InlineData("v?.Self(1)?.Next?.Total++", "Int?", null)]
    // The result would not convert, or the example is long.
    [InlineData("w.Small += 1", "UInt8?", null)]
    [InlineData("w.Small++", "UInt8?", null)]
    [InlineData("w.Total += 1.5", "Int?", null)]
    [InlineData("w.Total += if b {\n 1 } else { 2 }", "Int?", null)]
    public void NullableTarget_NeedsAPlainAssignment(string statement, string type, string? example, int column = 1)
    {
        var note = Assert.Single(Assert.Single(NotesIn(statement)));
        Assert.Equal($"{Line}:{column}: '{type}' may be null; use '=' with '??' or '!!' instead{(example is null ? "" : $", as in '{example}'")}", note);
    }

    [Fact]
    public void LocalThatIsNotNull_IsStillANullableTarget()
        => Assert.Equal(
            [[$"{Line}:32: 'Int?' may be null; use '=' with '??' or '!!' instead, as in 't = t!! + 1'"]],
            NotesIn("var t = n; if t != null { /**/ t += 1 }"));

    // An assignment has no value, and an initializer has no place for one.
    [Theory]
    [InlineData("let x = w.Total++", "+")]
    [InlineData("Print(--w.Total)", "-")]
    public void NullableTargetWhoseValueIsUsed_IsChangedInAStatementOfItsOwn(string statement, string @operator)
    {
        Assert.Equal([[$"{Line}:9: 'Int?' may be null; use '=' with '??' or '!!' in a statement of its own, as in 'w.Total = w.Total!! {@operator} 1'"]], NotesIn(statement));
        AssertErrors("var a: Int? = 1\nlet b = a++\nfunc Main() { }", "SILK2021 2:10: Operator '++' cannot be applied to an operand of type 'Int?'\n2:9: 'Int?' may be null");
    }

    [Fact]
    public void ValueOfACompoundAssignment_KeepsItsNote()
    {
        Assert.Equal([[$"{Line}:8: 'Int?' may be null; use '??', '!!' or check for null first"]], NotesIn("w.N += n"));
        Assert.Equal(
            [[
                $"{Line}:1: 'Int?' may be null; use '=' with '??' or '!!' instead, as in 'w.Total = w.Total!! + n!!'",
                $"{Line}:12: 'Int?' may be null; use '??', '!!' or check for null first",
            ]],
            NotesIn("w.Total += n"));
        // A 'String' and a value that may be null can be joined.
        Assert.Equal([[$"{Line}:1: 'String?' may be null; use '=' with '??' or '!!' instead, as in 'w.Text = w.Text!! + n'"]], NotesIn("w.Text += n"));
    }
}
