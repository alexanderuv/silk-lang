using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Which members of a smart-cast value of a struct may change it: those that it had before the test, because they run on the object,
/// and not those that only the struct has, because they run on a copy (rule 7.12.2).
/// </summary>
public sealed class BinderSmartCastMemberTests
{
    private const string Declarations = """
        struct Point(var X: Int) { mutating func Move() { X += 1 } }
        interface Counted { func Inc(): Int; let Shown: Int; let At: Point; func Next(n: Int = Inc()): Int; func Twice() { Inc() } }
        interface Raiser { func Raise() { (self as? Counted)?.Inc() } }
        struct Counter(var N: Int) : Counted, Raiser { override mutating func Inc(): Int { N += 1; return N }; override var Shown: Int get() = N mutating set(v) { N = v }; override var At: Point = Point(1); override func Next(n: Int): Int = n; mutating func Own() { N += 1 } }
        struct Apart(var N: Int) : Counted { override mutating func Counted.Inc(): Int { N += 1; return N }; override let Shown: Int = 1; override let At: Point = Point(1); override func Next(n: Int): Int = n; mutating func Inc(): Int { N += 100; return N } }

        """;

    private const string Note = "\n4:71: 'Counter.Inc' is declared here";

    [Fact]
    public void ValueOfABranch_HasOnlyTheMembersOfEachObject()
        => AssertErrors(
            $$"""
            {{Declarations}}func F(c: Counted, r: Raiser, b: Bool) { if c is Counter && r is Counter {
            (b ? c : r).Twice(); (b ? c : r).Inc() } }
            func Main() { }
            """,
            "SILK2105 7:34: Cannot call 'mutating' method 'Counter.Inc' because it belongs to a temporary copy");

    private static void AssertErrorsIn(string test, string statements, params string[] expected)
        => AssertErrors($"{Declarations}func F(c: Counted, v: Any, n: Any?, k: Counter?, b: Bool) {{ if {test} {{\n{statements}\n}} }}\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("c is Counter", "c.Inc(); c.Next(); c.Twice(); c.Raise(); c.At.X; c === c; c !== v as Counted; c === null; (b ? c : Counter(1)).Inc()")]
    [InlineData("v is Counted && v is Counter", "v.Inc(); v.Next(); v.Twice(); v === v")]
    [InlineData("v is Counter", "v.Twice(); v.Raise(); v.ToString()")]
    [InlineData("n is Counted? && n is Counter?", "n?.Inc(); n?.Next(); n?.Twice(); n === n; n!!.Inc()")]
    [InlineData("c is Apart", "c.Next(); c.Twice()")]
    public void MemberOfTheObject_CanChangeIt(string test, string statements) => AssertErrorsIn(test, statements);

    [Theory]
    [InlineData("c is Counter", "c.Own()", "SILK2105 7:3: Cannot call 'mutating' method 'Counter.Own' because 'c' is a parameter; copy it into a 'var' first")]
    [InlineData("c is Counter", "c.N = 1", "SILK2087 7:3: Cannot change 'N' because 'c' is a parameter; copy it into a 'var' first")]
    [InlineData("c is Counter", "c.Shown = 1", "SILK2087 7:3: Cannot change 'Shown' because 'c' is a parameter; copy it into a 'var' first")]
    [InlineData("c is Counter", "c.Shown++", "SILK2087 7:3: Cannot change 'Shown' because 'c' is a parameter; copy it into a 'var' first")]
    [InlineData("c is Counter", "c.At.X = 1", "SILK2087 7:6: Cannot change 'X' because 'c' is a parameter; copy it into a 'var' first")]
    [InlineData("c is Counter", "c.At.Move()", "SILK2105 7:6: Cannot call 'mutating' method 'Point.Move' because 'c' is a parameter; copy it into a 'var' first")]
    [InlineData("c is Apart", "c.Inc()", "SILK2105 7:3: Cannot call 'mutating' method 'Apart.Inc' because 'c' is a parameter; copy it into a 'var' first")]
    [InlineData("v is Counter", "v.Inc()", "SILK2105 7:3: Cannot call 'mutating' method 'Counter.Inc' because 'v' is a parameter; copy it into a 'var' first")]
    [InlineData("v is Counter", "v.Next()", "SILK2290 7:3: The default value of 'n' may change a copy of 'Counter', because 'Counter.Inc' is 'mutating'; pass an argument for it" + Note)]
    [InlineData("v is Counter", "v === v", "SILK2020 7:3: Operator '===' cannot be applied to operands of type 'Counter' and 'Counter'")]
    public void MemberOfTheStructAlone_CannotChangeACopy(string test, string statements, string expected) => AssertErrorsIn(test, statements, expected);

    [Theory]
    [InlineData("c is Counter", "(c as Counter).Inc()", "SILK2105 7:16: Cannot call 'mutating' method 'Counter.Inc' because it belongs to a temporary copy")]
    [InlineData("c is Counter", "(b ? c as Counter : Counter(1)).Inc()", "SILK2105 7:33: Cannot call 'mutating' method 'Counter.Inc' because it belongs to a temporary copy")]
    [InlineData("c is Counter", "let l = c; l.Inc()", "SILK2105 7:14: Cannot call 'mutating' method 'Counter.Inc' because 'l' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("c is Counter", "let l = c; l === c", "SILK2020 7:14: Operator '===' cannot be applied to operands of type 'Counter' and 'Counter'")]
    [InlineData("k != null", "k.Twice()", "SILK2285 7:3: Calling the default 'Counted.Twice' would change a copy of 'Counter', because its 'Inc' is 'mutating'; convert it to 'Counted' first and use that value, as in 'let c2: Counted = k'" + Note)]
    [InlineData("k != null", "k.Inc()", "SILK2105 7:3: Cannot call 'mutating' method 'Counter.Inc' because 'k' is a parameter; copy it into a 'var' first")]
    public void ValueWithoutAnObject_CannotChange(string test, string statements, string expected) => AssertErrorsIn(test, statements, expected);

    private const string Tested = """
        interface Counted { func Inc(): Int; var N: Int; func Twice() { Inc() }; var Two: Int get() = Inc() set(v) { Inc() } }
        interface Lister { func List() { }; func List(n: Int) }
        struct Counter(override var N: Int) : Counted, Lister { override mutating func Inc(): Int { N += 1; return N }; override mutating func List(n: Int) { }; mutating func Own() { }; mutating func Inc(by: Int) { }; mutating func Mix(n: Int) { }; func Mix() { }; var Free: Int = 0 }
        struct Rec(let Inner: Counted) : Lister { override mutating func List(n: Int) { } }
        class Holder { var C: Counted? = null }
        func Get(): Counted? = null

        """;

    private static void AssertInTest(string test, string use, params string[] expected)
        => AssertErrors(
            $"{Tested}func F(h: Holder, r: Lister, p: Counter?) {{ var c: Counted? = null; var a: Any = 1; var v: Counter? = null\nif {test} {{\n{use}\n}} }}\nfunc Main() {{ }}",
            expected);

    private const string MayBeNull = "on a value of type 'Counted?' because it may be null; use '?.' or '!!'";
    private const string Copy = "; copy it into a 'let' local and check the copy";
    private const string ChangesCopy = "would change a copy of 'Counter', because its 'N' is 'mutating'; convert it to 'Counted?' first and use that value, as in 'let c2: Counted? =";
    private const string NIsHere = "\n3:29: 'Counter.N' is declared here";

    /// <summary>
    /// A copy in a <c>let</c> holds the same object, so what changes that is fine on the copy too, and the error has the note (rule 7.15.2).
    /// </summary>
    [Theory]
    [InlineData("c is Counter", "c.Inc()", "SILK2351 9:3: Cannot use 'Inc' ", "8:4: 'c' is not smart-cast because 'c' is declared with 'var'")]
    [InlineData("c is Counter", "c.N = 5", "SILK2351 9:3: Cannot use 'N' ", "8:4: 'c' is not smart-cast because 'c' is declared with 'var'")]
    [InlineData("c is Counter", "c.N += 5", "SILK2351 9:3: Cannot use 'N' ", "8:4: 'c' is not smart-cast because 'c' is declared with 'var'")]
    [InlineData("c is Counter", "c.N--", "SILK2351 9:3: Cannot use 'N' ", "8:4: 'c' is not smart-cast because 'c' is declared with 'var'", "'!!'")]
    [InlineData("c is Counter", "c.Twice()", "SILK2351 9:3: Cannot use 'Twice' ", "8:4: 'c' is not smart-cast because 'c' is declared with 'var'")]
    [InlineData("c is Counter", "c.Two = 1", "SILK2351 9:3: Cannot use 'Two' ", "8:4: 'c' is not smart-cast because 'c' is declared with 'var'")]
    [InlineData("h.C is Counter", "h.C.Inc()", "SILK2351 9:5: Cannot use 'Inc' ", "8:4: 'h.C' is not smart-cast because 'C' is declared with 'var'")]
    [InlineData("Get() is Counter", "Get().Inc()", "SILK2351 9:7: Cannot use 'Inc' ", "8:4: 'Get()' is not smart-cast because it is the result of a call")]
    public void ChangeOfTheObject_HasTheNote(string test, string use, string error, string note, string ways = "'?.' or '!!'")
        => AssertInTest(test, use, $"{error}{MayBeNull.Replace("'?.' or '!!'", ways, StringComparison.Ordinal)}\n{note}{Copy}");

    [Theory]
    [InlineData("a is Counted && a is Counter", "a.Inc()", "SILK2065 9:3: The type 'Any' has no member named 'Inc'", "8:4: 'a' is not smart-cast because 'a' is declared with 'var'")]
    [InlineData("a is Counter", "a.Twice()", "SILK2065 9:3: The type 'Any' has no member named 'Twice'", "8:4: 'a' is not smart-cast because 'a' is declared with 'var'")]
    [InlineData("a is Counter", "a.Mix()", "SILK2065 9:3: The type 'Any' has no member named 'Mix'", "8:4: 'a' is not smart-cast because 'a' is declared with 'var'")]
    [InlineData("r is Rec && r.Inner is Counter", "r.Inner.List(1)", "SILK2065 9:9: The type 'Counted' has no member named 'List'", null)]
    [InlineData("r is Rec && r.Inner is Counter", "r.Inner.List()", "SILK2065 9:9: The type 'Counted' has no member named 'List'", "8:16: 'r.Inner' is not smart-cast because 'Rec' has a 'mutating' member that can replace it")]
    public void MemberThatTheDeclaredTypeDoesNotHave_HasTheNoteIfACopyCanUseIt(string test, string use, string error, string? note)
        => AssertInTest(test, use, note is null ? error : $"{error}\n{note}{Copy}");

    /// <summary>
    /// Only the struct has the member, so it would change a copy after the test too.
    /// </summary>
    [Theory]
    [InlineData("c.Own()", "SILK2065 9:3: The type 'Counted' has no member named 'Own'")]
    [InlineData("c.Free = 1", "SILK2065 9:3: The type 'Counted' has no member named 'Free'")]
    [InlineData("c.Mix(1)", "SILK2065 9:3: The type 'Counted' has no member named 'Mix'")]
    [InlineData("c.Inc(1)", "SILK2351 9:3: Cannot use 'Inc' " + MayBeNull)]
    public void ChangeOfTheStructAlone_HasNoNote(string use, string error) => AssertInTest("c is Counter", use, error);

    /// <summary>
    /// No check makes a default that would change a copy callable, so that is the error at once (rule 7.3.1), without the note.
    /// </summary>
    [Theory]
    [InlineData("p == null", "p.Twice()", 3, "Twice", "p")]
    [InlineData("p == null", "p?.Twice()", 4, "Twice", "p")]
    [InlineData("p == null", "p.Two", 3, "Two", "p")]
    [InlineData("v != null", "v.Twice()", 3, "Twice", "v")]
    [InlineData("v != null", "v.Two = 1", 3, "Two", "v")]
    public void DefaultThatWouldChangeACopy_IsTheErrorAtOnce(string test, string use, int column, string member, string value)
        => AssertInTest(test, use, $"SILK2285 9:{column}: Calling the default 'Counted.{member}' {ChangesCopy} {value}'{NIsHere}");

    /// <summary>
    /// The number and names of the arguments tell which of several methods is meant. That one decides whether the error is at once that it
    /// would change a copy, and whether there is a note, also where the call is further right than the value. If only the types of the
    /// arguments tell, the error is that the value may be null, with the note if one of the methods can be called on a copy.
    /// </summary>
    [Theory]
    [InlineData("s.Go()", "A.Go", "Up", "4:54", "a")]
    [InlineData("s.Go(1)", "B.Go", "Down", "4:94", "b2")]
    [InlineData("s.Mix(k: 1)", "A.Mix", "Up", "4:54", "a")]
    public void DefaultThatTheArgumentsMean_IsTheErrorAtOnce(string use, string member, string mutating, string declaredAt, string local)
        => AssertErrorsWithOverloads(use,
            $"SILK2285 9:3: Calling the default '{member}' would change a copy of 'S', because its '{mutating}' is 'mutating'; convert it to '{member[0]}?' first and use that value, as in 'let {local}: {member[0]}? = s'\n{declaredAt}: 'S.{mutating}' is declared here");

    [Theory]
    [InlineData("s.Go(1, 2)", "9:3: Cannot use 'Go'", "S?", "s")]
    [InlineData("s.Mix(s: \"\")", "9:3: Cannot use 'Mix'", "S?", "s")]
    [InlineData("s.Mix(\"\")", "9:3: Cannot use 'Mix'", "S?", "s")]
    [InlineData("s.Mix(1)", "9:3: Cannot use 'Mix'", "S?", "s")]
    [InlineData("s.Mix(wrong)", "9:3: Cannot use 'Mix'", "S?", "s")]
    [InlineData("s.Pick(1)", "9:3: Cannot use 'Pick'", "S?", null)]
    [InlineData("s.Add(\"\")", "9:3: Cannot use 'Add'", "S?", null)]
    [InlineData("b.In.Go(1, 2)", "9:3: Cannot use 'In'", "Box?", "b")]
    [InlineData("b.In.Mix(\"\")", "9:3: Cannot use 'In'", "Box?", "b")]
    [InlineData("b.In.Go()", "9:3: Cannot use 'In'", "Box?", null)]
    [InlineData("b.In.Mix(k: 1)", "9:3: Cannot use 'In'", "Box?", null)]
    [InlineData("b.In.Two = 1", "9:3: Cannot use 'In'", "Box?", null)]
    public void MethodThatTheArgumentsMean_DecidesAboutTheNote(string use, string error, string type, string? noted)
        => AssertErrorsWithOverloads(use,
            $"SILK2351 {error} on a value of type '{type}' because it may be null; use '?.' or '!!'"
                + (noted is null ? "" : $"\n8:{(noted == "s" ? 4 : 17)}: '{noted}' is not smart-cast because '{noted}' is declared with 'var'{Copy}"));

    private static void AssertErrorsWithOverloads(string use, string error)
        => AssertErrors(
            $$"""
            interface A { func Up(); func Go() { Up() }; func Pick(n: Int) { Up() }; func Mix(k: Int) { Up() }; var Two: Int get() = 1 set(v) { Up() } }
            interface B { func Down(); func Go(n: Int) { Down() }; func Pick(s: String) { Down() } }
            class Box(let In: S)
            struct S(var N: Int) : A, B { override mutating func Up() { N += 1 }; override mutating func Down() { N -= 1 }; func Go(n: Int, m: Int) { }; func Mix(s: String) { }; func Add(s: String) { }; mutating func Add(n: Int) { } }
            func F() {
            var s: S? = S(1)
            var b: Box? = null
            if s != null && b != null {
            {{use}}
            } }
            func Main() { }
            """,
            error);

    private const string Overloads = """
        interface A { func Up(); func Go(n: Int): String { Up(); return "" } }
        struct S(var N: Int) : A { override mutating func Up() { N += 1 }; func Go(s: String): String = s }

        """;

    /// <summary>
    /// To choose the error or its note leaves nothing behind: what the arguments would prove is not proved after the call.
    /// </summary>
    [Fact]
    public void ArgumentsOfACallWithAnError_ProveNothingAfterIt()
        => AssertErrors(
            $$"""
            {{Overloads}}func F(p: S?, q: Any?, r: String?) {
            p.Go(q as String)
            if q is Int { Print(1) }
            p.Go(r!!)
            var v = p; if v != null { v.Go(r!!) }
            p.Go(1, 2, r!!)
            var z = r
            z = null
            Print(r ?? "none")
            }
            func Main() { }
            """,
            $"SILK2351 4:3: {GoMayBeNull}",
            $"SILK2351 6:3: {GoMayBeNull}",
            $"SILK2351 7:29: {GoMayBeNull.Replace(", '!!' or check for null first", " or '!!'", StringComparison.Ordinal)}\n7:15: 'v' is not smart-cast because 'v' is declared with 'var'{Copy}",
            $"SILK2351 8:3: {GoMayBeNull}");

    [Fact]
    public void ErrorOfAFunctionInTheArguments_IsStillReported()
        => AssertErrors(
            $$"""
            {{Overloads}}func F(p: S?) { p.Go(Bad()) }
            func Bad() = unknown.Foo("x")
            func Main() { }
            """,
            $"SILK2351 3:19: {GoMayBeNull}",
            "SILK2001 4:14: The name 'unknown' does not exist in the current context");

    private const string GoMayBeNull = "Cannot use 'Go' on a value of type 'S?' because it may be null; use '?.', '!!' or check for null first";
}
