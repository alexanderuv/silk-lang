using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The note that an error has where a test would have prevented it if smart casts applied to the value (rules 7.12 to 7.15).
/// <see cref="BinderSmartCastPropertyTests"/> has the kinds of properties.
/// </summary>
public sealed class BinderUnusedTestTests
{
    private const string Declarations = """
        open class Animal { }
        class Dog(let Tag: String?) : Animal() { func Bark(n: Int): Int = n; var Age: Int = 3; func G(): Int = 1 }
        struct Inner(var V: Int) { mutating func Up() { V = 2 } }
        struct Point(var X: Int, var In: Inner) { mutating func Go() { X = 1 }; func Stay() { } }
        class Holder { var P: Point? = null; let Friend: Holder? = null; var S: String? = null; let Fixed: Inner = Inner(1); var Free: Inner = Inner(1) }
        func Find(n: Int): String? = null
        func One(s: String): Int = 1
        interface Aging { var Years: Int }; interface Aged { let Years: Int }
        func F(h: Holder, c: Bool, error: System.Exception): Int {
        var x: String? = ""; var y: String? = ""; var n: Int? = 1; var a: Any? = 1; var b: Bool? = true
        """;

    /// <summary>
    /// Asserts which errors <paramref name="statements"/> have, by their columns, each with the column of its note, the value and the reason.
    /// </summary>
    private static void AssertNotes(string statements, params string[] expected)
    {
        const string Start = "' is not smart-cast because ";
        const string Advice = "; copy it into a 'let' local and check the copy";
        var (_, diagnostics, text) = Analyze($"{Declarations}\n{statements}\nreturn 0 }}\nfunc Main() {{ }}");
        Assert.Equal(expected, diagnostics
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .OrderBy(static diagnostic => diagnostic.Span.Start)
            .Select(diagnostic => string.Join(" ",
            [
                ColumnOf(diagnostic.Span.Start),
                .. diagnostic.Notes.Where(static note => note.Message.Contains(Start)).Select(note =>
                {
                    Assert.EndsWith(Advice, note.Message);
                    return $"<- {ColumnOf(note.Span.Start)} {note.Message[1..^Advice.Length].Replace(Start, ": ")}";
                }),
            ])));

        string ColumnOf(int offset) => $"{text.GetLineAndColumn(offset).Column}";
    }

    private const string XIsVar = "x: 'x' is declared with 'var'";
    private const string AIsVar = "a: 'a' is declared with 'var'";
    private const string NIsVar = "n: 'n' is declared with 'var'";

    [Theory]
    [InlineData("if x != null { x.Length }", "18 <- 4 " + XIsVar)]
    [InlineData("if null != x { x.Length }", "18 <- 4 " + XIsVar)]
    [InlineData("if x == null { } else { x.Length }", "27 <- 4 " + XIsVar)]
    [InlineData("if !(x == null) { x.Length }", "21 <- 6 " + XIsVar)]
    [InlineData("var d: Dog? = null; if null !== d { d.Tag }", "39 <- 24 d: 'd' is declared with 'var'")]
    [InlineData("if x != null && x.Length > 1 { }", "19 <- 4 " + XIsVar)]
    [InlineData("if x == null || x.Length > 1 { }", "19 <- 4 " + XIsVar)]
    [InlineData("if x == null || c { return 1 }; x.Length", "35 <- 4 " + XIsVar)]
    [InlineData("if a is Dog { a.Bark(1) }", "17 <- 4 " + AIsVar)]
    [InlineData("if a !is Dog { return 1 }; a.Bark(1)", "30 <- 4 " + AIsVar)]
    [InlineData("if x !is String? { } else { x.Length }", "31")]
    [InlineData("if a !is Int? { a.GetHashCode() }", "19 <- 4 " + AIsVar)]
    [InlineData("let k = x != null ? x.Length : 0", "23 <- 9 " + XIsVar)]
    [InlineData("when x { null -> { }; else -> x.Length }", "33 <- 10 " + XIsVar)]
    [InlineData("when a { is Dog -> a.Bark(1); !is String, null -> { }; else -> a.Length }", "22 <- 10 " + AIsVar, "66 <- 31 " + AIsVar)]
    [InlineData("when { x == null -> { }; else -> x.Length }", "36 <- 8 " + XIsVar)]
    [InlineData("while true { if x == null { break }; x.Length }", "40 <- 17 " + XIsVar)]
    [InlineData("while x == null { }; x.Length", "24 <- 7 " + XIsVar)]
    [InlineData("while c { if x != null { break }; return 1 }; x.Length", "49")]
    [InlineData("while true { if x != null { break } }; x.Length", "42 <- 17 " + XIsVar)]
    [InlineData("x!!; x.Length", "8 <- 1 " + XIsVar)]
    [InlineData("let k = x ?? return 1; x.Length", "26 <- 9 " + XIsVar)]
    [InlineData("a as Dog; a.Bark(1)", "13 <- 1 " + AIsVar)]
    [InlineData("a as Wrong; a.Bark(1)", "6", "15")]
    public void EveryFormOfTest_IsNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    [Theory]
    [InlineData("if x != null { One(x); return c ? 1 : One(s: x) }", "20 <- 4 " + XIsVar, "46 <- 4 " + XIsVar)]
    [InlineData("if x != null { let s: String = x; h.S = x; var t = \"\"; t = x }", "32 <- 4 " + XIsVar, "60 <- 4 " + XIsVar)]
    [InlineData("if n != null { return n }", "23 <- 4 " + NIsVar)]
    [InlineData("if n != null { return c ? n : 1 }", "27 <- 4 " + NIsVar)]
    [InlineData("if b != null { if b { } }", "19 <- 4 b: 'b' is declared with 'var'")]
    [InlineData("if a is Dog { a?.Bark(1); a?.Age; a.Age = 1; a?.Age = 2 }",
        "18 <- 4 " + AIsVar, "30 <- 4 " + AIsVar, "37 <- 4 " + AIsVar, "49 <- 4 " + AIsVar)]
    public void EveryUse_IsNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    [Theory]
    [InlineData("if error.StackTrace != null { error.StackTrace.Length }", "48 <- 4 error.StackTrace: 'StackTrace' is declared in another assembly")]
    [InlineData("if h /* the holder */ .S != null { h.S.Length }", "40 <- 4 h.S: 'S' is declared with 'var'")]
    public void EveryKindOfValue_IsNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    /// <summary>
    /// The note is at the closest test that proves what the use needs, on every path to it.
    /// </summary>
    [Theory]
    [InlineData("if a != null { if a is Dog { a.Bark(1); let any: Any = a } }", "32 <- 19 " + AIsVar, "56 <- 19 " + AIsVar)]
    [InlineData("if a is Dog { if a != null { a.Bark(1); let any: Any = a } }", "32 <- 4 " + AIsVar, "56 <- 18 " + AIsVar)]
    [InlineData("if a is Dog? { if a != null { a.Bark(1) } }", "33 <- 19 " + AIsVar)]
    [InlineData("if a is Dog? { a?.Bark(1) }", "19 <- 4 " + AIsVar)]
    [InlineData("if x != null { if x != null { x.Length } }", "33 <- 19 " + XIsVar)]
    [InlineData("if c { if x == null { return 1 } } else { if x == null { return 2 } }; x.Length", "74 <- 46 " + XIsVar)]
    [InlineData("if c { if x == null { return 1 } }; x.Length", "39")]
    [InlineData("if a is Dog || a is Animal { let z: Animal = a; a.Bark(1) }", "46 <- 16 " + AIsVar, "51")]
    [InlineData("if x != null { if c { let x: String? = null; x.Length } }", "48")]
    public void ClosestTest_IsNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    /// <summary>
    /// A test says nothing about a value that is assigned after it, also by an earlier run of a loop.
    /// </summary>
    [Theory]
    [InlineData("if x != null { x = Find(1); x.Length }", "31")]
    [InlineData("if n != null { System.Int32.TryParse(\"\", &n); let m: Int = n }", "43", "60")]
    [InlineData("if x != null { if c { x = null; return 1 }; x.Length }", "47 <- 4 " + XIsVar)]
    [InlineData("if x != null { if c { x = null } else { x.Length }; x.Length }", "43 <- 4 " + XIsVar, "55")]
    [InlineData("if x != null { while c { x.Length }; x.Length }", "28 <- 4 " + XIsVar, "40 <- 4 " + XIsVar)]
    [InlineData("if x != null { while c { do { x.Length } while c; x = null }; x.Length }", "33", "65")]
    [InlineData("if x != null { for k in 0...2 { x.Length; h.S = null }; x = null }", "35 <- 4 " + XIsVar)]
    [InlineData("while c { if x != null { x.Length; x = null } }", "28 <- 14 " + XIsVar)]
    [InlineData("if h.S != null { h.S = null; h.S.Length }", "34")]
    [InlineData("if x != null { for e in h { x = null }; x.Length }", "25", "43")]
    [InlineData("if x != null { try { x = null } catch e: System.Exception { }; x.Length }", "16", "66")]
    [InlineData("if x != null { func G() { x = null }; x.Length }", "16", "41")]
    [InlineData("if x != null { for e in h { y = null }; x.Length }", "25", "43 <- 4 " + XIsVar)]
    public void AssignedValue_IsNotNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    /// <summary>
    /// A copy would not help, so nothing is said.
    /// </summary>
    [Theory]
    [InlineData("if a != null { a.Length }", "18")]
    [InlineData("if a is Aging && a is Aged { a.Years = 1; a.Years }", "32", "45 <- 18 " + AIsVar)]
    [InlineData("if a is Int? { a.ToString() }", "18")]
    [InlineData("if a !is Point? { } else { a.X; a.X = 1; a.Stay(); a.Wrong }", "30", "35", "44", "54")]
    [InlineData("when a { !is Int? -> { }; in 1...3 -> { }; else -> { } }", "27")]
    [InlineData("if a is Dog { a.Bark(c) }", "17 <- 4 " + AIsVar)]
    [InlineData("if x === null { return 1 }; x.Length", "6", "31")]
    [InlineData("if x == null { retrun }; x.Length", "16", "28")]
    [InlineData("if a !is Wrong { return 1 }; a.Bark(1)", "10", "32")]
    [InlineData("if a is Wrong? { } else { a.ToString() }", "9", "29")]
    [InlineData("when n { in 1...3 -> { }; else -> { let m: Int = n } }", "10", "50")]
    [InlineData("while true { if x != null { One(x) } }; x.Length", "33 <- 17 " + XIsVar, "43")]
    [InlineData("if x?.Length != null { x.Length }", "26")]
    [InlineData("let t = x != null; if t { x.Length }", "29")]
    [InlineData("if h.P != null { h.P.X = 1; h.P.Go(); h.P.In.V = 1; h.P.In.Up(); let v = h.P.X; h.P.Stay() }",
        "22", "33", "43", "57", "78 <- 4 h.P: 'P' is declared with 'var'", "85 <- 4 h.P: 'P' is declared with 'var'")]
    [InlineData("if a is Dog { a.Tag = \"\"; a.Age = 1; a.Tag }", "17", "29 <- 4 " + AIsVar, "40 <- 4 " + AIsVar)]
    [InlineData("if a is String { a.Length = 1 }", "20")]
    [InlineData("if a is Holder { a.Fixed.V = 1; a.Fixed.Up(); a.Free.V = 1; a.Free.Up(); a.Fixed.V }",
        "20", "35", "49 <- 4 " + AIsVar, "63 <- 4 " + AIsVar, "76 <- 4 " + AIsVar)]
    public void UseThatACopyDoesNotAllow_IsNotNoted(string statements, params string[] expected) => AssertNotes(statements, expected);
}
