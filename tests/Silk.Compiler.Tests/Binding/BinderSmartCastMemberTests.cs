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
    [InlineData("k != null", "k.Twice()", "SILK2285 7:3: Calling the default 'Counted.Twice' would change a copy of 'Counter', because its 'Inc' is 'mutating'; call it on '(... as Counted)'" + Note)]
    [InlineData("k != null", "k.Inc()", "SILK2105 7:3: Cannot call 'mutating' method 'Counter.Inc' because 'k' is a parameter; copy it into a 'var' first")]
    public void ValueWithoutAnObject_CannotChange(string test, string statements, string expected) => AssertErrorsIn(test, statements, expected);
}
