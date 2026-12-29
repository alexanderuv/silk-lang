using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The note that an error has where a test would have prevented it if smart casts applied to the value.
/// <see cref="BinderSmartCastPropertyTests"/> has the kinds of properties.
/// </summary>
public sealed class BinderUnusedTestTests
{
    private const string Declarations = """
        open class Animal { }
        class Dog(let Tag: String?) : Animal() { func Bark(n: Int): Int = n; var Age: Int = 3; func G(): Int = 1 }
        struct Inner(var V: Int) { mutating func Up() { V = 2 } }
        struct Point(var X: Int, var In: Inner) { mutating func Go() { X = 1 }; func Stay() { } }
        class Holder { var P: Point? = null; let Friend: Holder? = null; var S: String? = null; let Fixed: Inner = Inner(1); var Free: Inner = Inner(1); func Get(n: Int): String? = null; let Id: String? = null; let Pet: Animal = Animal(); let List: System.Collections.ArrayList? = null }
        func Find(n: Int, s: String? = null): String? = null
        func One(s: String): Int = 1
        interface Aging { var Years: Int }; interface Aged { let Years: Int }
        class Wine : Aging, Aged { override var Years: Int = 1 }; func Store(w: Aging) { }; func Store(w: Aged) { }
        func Over(s: String) { }; func Over(n: Int) { }
        func Both(c: System.ICloneable, a: Animal) { }; func Pick(a: Animal, n: Int) { }; func Pick(c: System.ICloneable) { }; func On(d: System.DayOfWeek, s: String) { }; func On(d: Int, s: String) { }
        func Td(a: Animal, b: String) { }; func Td(a: String, b: Int) { }
        struct Bits(var C: System.Collections.Specialized.BitVector32) { }; class Bitty(var C: System.Collections.Specialized.BitVector32, let T: String) { }
        func Two(a: String, b: String) { }; func Two(a: Int, b: Int) { }
        func F(h: Holder, c: Bool, i: Int, list: System.Collections.ArrayList, error: System.Exception): Int {
        var x: String? = ""; var y: String? = ""; var n: Int? = 1; var a: Any? = 1; var b: Bool? = true; var o: Any = 1; var z: System.ICloneable? = null; var sum = 1; var g: Holder? = null
        """;

    /// <summary>
    /// Asserts which errors <paramref name="statements"/> have, by their columns, each with the column of its note, the value and the reason.
    /// </summary>
    private static void AssertNotes(string statements, params string[] expected)
    {
        const string Start = "' is not smart-cast because ";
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
    private const string ZIsVar = "z: 'z' is declared with 'var'";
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
    [InlineData("if x == null && true { return 1 }; x.Length", "38 <- 4 " + XIsVar)]
    [InlineData("if x != null || true { x.Length }", "26")]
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
    [InlineData("if x == \"a\" { x.Length }", "17 <- 4 " + XIsVar)]
    [InlineData("if \"a\" != x { return 1 }; x.Length", "29 <- 4 " + XIsVar)]
    [InlineData("if h.S == \"a\" || h.S == \"b\" { h.S.Length }", "35 <- 18 h.S: 'S' is declared with 'var'")]
    [InlineData("if h?.S == \"a\" { h?.S.Length }", "23 <- 4 h?.S: it is a safe call")]
    [InlineData("when x { \"a\" -> x.Length; else -> x.Length }", "19 <- 10 " + XIsVar, "37")]
    [InlineData("when \"a\" { x -> x.Length }", "19 <- 12 " + XIsVar)]
    [InlineData("if x == 5 { x.Length }", "6", "15")]
    [InlineData("when x { 5 -> x.Length }", "10", "17")]
    [InlineData("var v: System.Version?; if v == (System.Version.TryParse(\"1\", &v) ? System.Version() : System.Version()) { v.Major }", "110")]
    [InlineData("let k: System.Version? = null; var v: System.Version?; if k == (System.Version.TryParse(\"1\", &v) ? v!! : v!!) { v.Major }", "115 <- 106 v: 'v' is declared with 'var'")]
    [InlineData("let k: System.Version? = null; var v: System.Version?; when k { (System.Version.TryParse(\"1\", &v) ? v!! : v!!) -> v.Major }", "117 <- 107 v: 'v' is declared with 'var'")]
    [InlineData("while true { if x != null { break } }; x.Length", "42 <- 17 " + XIsVar)]
    [InlineData("x!!; x.Length", "8 <- 1 " + XIsVar)]
    [InlineData("let k = x ?? return 1; x.Length", "26 <- 9 " + XIsVar)]
    [InlineData("a as Dog; a.Bark(1)", "13 <- 1 " + AIsVar)]
    [InlineData("a as Wrong; a.Bark(1)", "6", "15")]
    [InlineData("if !String.IsNullOrEmpty(x) { x.Length }", "33 <- 5 " + XIsVar)]
    [InlineData("if String.IsNullOrEmpty(value: (h.S)) { return 1 }; h.S.Length", "57 <- 4 h.S: 'S' is declared with 'var'")]
    [InlineData("System.ArgumentNullException.ThrowIfNull(n); sum += n", "50 <- 1 " + NIsVar)]
    [InlineData("System.ArgumentNullException.ThrowIfNull(x); x = null; x.Length", "58")]
    [InlineData("var v: System.Version?; while !System.Version.TryParse(\"1\", &v) { }; v.Major", "72 <- 32 v: 'v' is declared with 'var'")]
    [InlineData("var v: System.Version?; if v != null && System.Version.TryParse(\"1\", &v) { }; v.Major", "81")]
    public void EveryFormOfTest_IsNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    [Theory]
    [InlineData("if x != null { One(x); return x == \"\" ? 1 : One(s: x) }", "20 <- 4 " + XIsVar, "52 <- 4 " + XIsVar)]
    [InlineData("if x != null { let s: String = x; h.S = x; var t = \"\"; t = x }", "32 <- 4 " + XIsVar, "60 <- 4 " + XIsVar)]
    [InlineData("if n != null { return n }", "23 <- 4 " + NIsVar)]
    [InlineData("if n != null { return c ? n : 1 }", "27 <- 4 " + NIsVar)]
    [InlineData("if n != null { sum += n; -n; n > 1 }", "20 <- 4 " + NIsVar, "26 <- 4 " + NIsVar, "32 <- 4 " + NIsVar)]
    [InlineData("if n != null { for k in 0...n { } }", "29 <- 4 " + NIsVar)]
    [InlineData("if n != null { when n { in 1...3 -> { } } }", "25 <- 4 " + NIsVar)]
    [InlineData("if b != null { if b { } }", "19 <- 4 b: 'b' is declared with 'var'")]
    [InlineData("if b != null && b { }", "14 <- 4 b: 'b' is declared with 'var'")]
    [InlineData("if x != null { x[0]; Over(x); Two(x, \"\") }", "16 <- 4 " + XIsVar, "22 <- 4 " + XIsVar, "31 <- 4 " + XIsVar)]
    [InlineData("if a is String? { a?[0] }", "20 <- 4 " + AIsVar)]
    [InlineData("if a is System.Collections.ArrayList? { a?[0]; a?[0] = 1 }", "42 <- 4 " + AIsVar, "49 <- 4 " + AIsVar)]
    [InlineData("if a is System.Collections.ArrayList { a?[0]; a?[0] = 1 }", "41 <- 4 " + AIsVar, "48 <- 4 " + AIsVar)]
    [InlineData("if a is Dog? { a!!.Age; One(a!!); (a!!).Bark(1); a!!.Wrong }", "20 <- 4 " + AIsVar, "29", "41 <- 4 " + AIsVar, "54")]
    [InlineData("if a is Dog? && y != null { Td(a!!, y) }", "29 <- 4 " + AIsVar + " <- 17 y: 'y' is declared with 'var'")]
    [InlineData("if a is String? && y != null { Two(a!!, y) }", "32 <- 4 " + AIsVar + " <- 20 y: 'y' is declared with 'var'")]
    [InlineData("if a is Bitty { a.C[1] = true }", "19 <- 4 " + AIsVar)]
    [InlineData("if o is System.Collections.ArrayList { o[0] }", "41 <- 4 o: 'o' is declared with 'var'")]
    [InlineData("if a is Dog { a?.Bark(1); a?.Age; a.Age = 1; a?.Age = 2 }",
        "18 <- 4 " + AIsVar, "30 <- 4 " + AIsVar, "37 <- 4 " + AIsVar, "49 <- 4 " + AIsVar)]
    [InlineData("if x != null && y != null { Two(x, y) }", "29 <- 4 " + XIsVar + " <- 17 y: 'y' is declared with 'var'")]
    [InlineData("if n != null { n + n; Two(n, n) }", "18 <- 4 " + NIsVar, "23 <- 4 " + NIsVar)]
    public void EveryUse_IsNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    [Theory]
    [InlineData("if Find(1) != null { Find(1).Length }", "30 <- 4 Find(1): it is the result of a call")]
    [InlineData("if Find(i + 1, s: \"a\") != null { Find( i+1, \"a\" ).Length }", "51 <- 4 Find(i + 1, s: \"a\"): it is the result of a call")]
    [InlineData("if Find(1) != null { Find(2).Length }", "30")]
    [InlineData("if Find(sum++) != null { Find(sum++).Length }", "38")]
    [InlineData("if Find(One(\"\")) != null { Find(One(\"\")).Length }", "42 <- 4 Find(One(\"\")): it is the result of a call")]
    [InlineData("if Find(s: \"a\", n: 1) != null { Find(n: 1, s: \"a\").Length }", "52 <- 4 Find(s: \"a\", n: 1): it is the result of a call")]
    [InlineData("if Find(1, x!!) != null { Find(1, x).Length }", "38 <- 4 Find(1, x!!): it is the result of a call")]
    [InlineData("if x != null && Find(1, x) != null { Find(1, x!!).Length }", "51 <- 17 Find(1, x): it is the result of a call")]
    [InlineData("if h.Get(1) != null { h.Get(1).Length }", "32 <- 4 h.Get(1): it is the result of a call")]
    [InlineData("if list[i] is Dog { list[i].Bark(1); list[0].Bark(1) }", "29 <- 4 list[i]: it is an indexed value", "46")]
    [InlineData("let all = list.ToArray(); if all[0] is Dog { all[0].Bark(1); all[0] = 1; all[0].Bark(1) }",
        "53 <- 30 all[0]: it is an indexed value", "81")]
    [InlineData("if error.StackTrace != null { error.StackTrace.Length }", "48 <- 4 error.StackTrace: 'StackTrace' is declared in another assembly")]
    [InlineData("if h /* the holder */ .S != null { h.S.Length }", "40 <- 4 h.S: 'S' is declared with 'var'")]
    public void EveryKindOfValue_IsNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    /// <summary>
    /// A value that is reached through a safe call is not smart-cast for that reason, whatever else is true of its parts.
    /// </summary>
    [Theory]
    [InlineData("if g?.S != null { One(g?.S) }", "23 <- 4 g?.S: it is a safe call")]
    [InlineData("if g?.Id != null { One(g?.Id) }", "24 <- 4 g?.Id: it is a safe call")]
    [InlineData("if h?.Id != null { One(h?.Id) }", "24 <- 4 h?.Id: it is a safe call")]
    [InlineData("if g?.Get(i) != null { One(g?.Get(i)) }", "28 <- 4 g?.Get(i): it is a safe call")]
    [InlineData("if g?.List?[0] is String { One(g?.List?[0]) }", "32 <- 4 g?.List?[0]: it is a safe call")]
    [InlineData("if g?.Friend?.Friend?.Id != null { One(g?.Friend?.Friend?.Id) }", "40 <- 4 g?.Friend?.Friend?.Id: it is a safe call")]
    [InlineData("if g?.Friend!!.S != null { One(g?.Friend!!.S) }", "32 <- 4 g?.Friend!!.S: it is a safe call")]
    [InlineData("if Find(1, g?.Id) != null { One(Find(1, g?.Id)) }", "33 <- 4 Find(1, g?.Id): it is the result of a call")]
    [InlineData("if g?.Pet is Dog { g?.Pet.Bark(1); g?.Pet?.Bark(1); g?.Pet.Trim() }", "27 <- 4 g?.Pet: it is a safe call", "44 <- 4 g?.Pet: it is a safe call", "60")]
    [InlineData("if g?.P != null { g?.P.X }", "24 <- 4 g?.P: it is a safe call")]
    [InlineData("if g?.P != null { g?.P.X = 1 }", "19")]
    // The forms of tests.
    [InlineData("if g?.S == null { return 1 }; One(g?.S)", "35 <- 4 g?.S: it is a safe call")]
    [InlineData("g?.S!!; One(g?.S)", "13 <- 1 g?.S: it is a safe call")]
    [InlineData("let k = g?.S ?? return 1; One(g?.S)", "31 <- 9 g?.S: it is a safe call")]
    [InlineData("g?.Pet as Dog; g?.Pet.Bark(1)", "23 <- 1 g?.Pet: it is a safe call")]
    [InlineData("when g?.S { null -> { }; else -> One(g?.S) }", "38 <- 13 g?.S: it is a safe call")]
    [InlineData("if !String.IsNullOrEmpty(g?.S) { One(g?.S) }", "38 <- 5 g?.S: it is a safe call")]
    // Where the receiver is known not to be null, the value is the same.
    [InlineData("if g?.S != null { One(g!!.S) }", "23 <- 4 g?.S: it is a safe call")]
    [InlineData("if h.S != null { One(h?.S) }", "22 <- 4 h.S: 'S' is declared with 'var'")]
    [InlineData("let f = g; if f?.Pet.G() != null { }; if f?.Pet is Dog && f != null { f?.Pet.Bark(1) }", "22", "78 <- 42 f?.Pet: it is a safe call")]
    [InlineData("let f = g; if f != null && f?.S != null && f?.Id != null { One(f?.S); One(f?.Id) }", "64 <- 28 f?.S: it is a safe call", "75 <- 44 f?.Id: it is a safe call")]
    // A copy has the type of the safe call, which may be null where the member is not.
    [InlineData("if g?.Pet is Dog? { g!!.Pet.Bark(1); g?.Pet.Bark(1); g?.Pet?.Bark(1) }", "29", "45", "62 <- 4 g?.Pet: it is a safe call")]
    // What changes in between.
    [InlineData("if g?.S != null { g = null; One(g?.S) }", "33")]
    [InlineData("if g?.S != null { g?.S = null; One(g?.S) }", "36")]
    [InlineData("if g?.S != null { g?.P = null; One(g?.S) }", "36 <- 4 g?.S: it is a safe call")]
    [InlineData("if g?.Get(sum) != null { One(g?.Get(sum)); sum++; One(g?.Get(sum)) }", "30 <- 4 g?.Get(sum): it is a safe call", "55")]
    [InlineData("if g?.Get(sum) != null && sum++ > 0 { One(g?.Get(sum)) }", "43")]
    [InlineData("if g?.List?[0] is String { while c { One(g?.List?[0]); list[0] = 1 } }", "42")]
    // What is no test of the value.
    [InlineData("if g?.Friend?.S != null { One(g?.S); One(g?.Friend?.Id) }", "31", "42")]
    [InlineData("if g?.S == null { One(g?.S) }", "23")]
    [InlineData("if h.Id != null { One(h?.Id) }", "23")]
    // What the arguments prove is another matter.
    [InlineData("if g?.Get(n!!) != null { sum = n; One(g?.Get(n!!)) }", "32 <- 11 " + NIsVar, "39 <- 4 g?.Get(n!!): it is a safe call")]
    public void SafeCall_IsNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    /// <summary>
    /// The note is at the closest test that proves what the use needs, on every path to it.
    /// </summary>
    [Theory]
    [InlineData("if a != null { if a is Dog { a.Bark(1) } }", "32 <- 19 " + AIsVar)]
    [InlineData("if a != null { if a is Dog { let any: Any = a } }", "45 <- 19 " + AIsVar)]
    [InlineData("if a is Dog { if a != null { a.Bark(1) } }", "32 <- 4 " + AIsVar)]
    [InlineData("if a is Dog { if a != null { let any: Any = a } }", "45 <- 18 " + AIsVar)]
    [InlineData("if a is Dog? { if a != null { a.Bark(1) } }", "33 <- 19 " + AIsVar)]
    [InlineData("if a is Dog? { a?.Bark(1) }", "19 <- 4 " + AIsVar)]
    [InlineData("if x != null { if x != null { x.Length } }", "33 <- 19 " + XIsVar)]
    [InlineData("if c { if x == null { return 1 } } else { if x == null { return 2 } }; x.Length", "74 <- 46 " + XIsVar)]
    [InlineData("if c { if x == null { return 1 } }; x.Length", "39")]
    [InlineData("if a is Dog || a is Animal { let z: Animal = a; a.Bark(1) }", "46 <- 16 " + AIsVar, "51")]
    [InlineData("if x != null { On(.Monday, x) }", "16 <- 4 " + XIsVar)]
    [InlineData("if x != null { if c { let x: String? = null; x.Length } }", "48")]
    public void ClosestTest_IsNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    /// <summary>
    /// A copy has all types that are proved for it, and the declared one. The note is at the test for the one that the use needs.
    /// </summary>
    [Theory]
    [InlineData("if a is Animal && a is System.ICloneable { a.Clone(); let p: Animal = a; Both(a, a); a.Trim() }", "46 <- 19 " + AIsVar, "71 <- 4 " + AIsVar, "79 <- 19 " + AIsVar, "82 <- 4 " + AIsVar, "88")]
    [InlineData("if z is Animal { z.Clone(); Both(z, Dog(null)) }", "20 <- 4 " + ZIsVar, "34 <- 4 " + ZIsVar)]
    [InlineData("if z is Animal { let p: Animal = z; Both(z!!, z) }", "34 <- 4 " + ZIsVar, "47 <- 4 " + ZIsVar)]
    [InlineData("if z is Animal { let p: System.ICloneable = c ? z : z!! }", "49 <- 4 " + ZIsVar)]
    [InlineData("if z is Animal { let q: Animal = c ? z : Dog(null) }", "38 <- 4 " + ZIsVar)]
    [InlineData("if a is Animal && a is System.ICloneable { Pick(a, 1); Pick(a) }", "49 <- 4 " + AIsVar, "61 <- 19 " + AIsVar)]
    [InlineData("if a is Aging && a is Wine { Store(a); a.Years }", "30", "42 <- 18 " + AIsVar)]
    public void ValueWithSeveralTypes_IsNotedForTheOneThatIsNeeded(string statements, params string[] expected) => AssertNotes(statements, expected);

    /// <summary>
    /// A test says nothing about a value that is assigned after it, also by an earlier run of a loop.
    /// </summary>
    [Theory]
    [InlineData("if x != null { x = Find(1); x.Length }", "31")]
    [InlineData("if n != null { System.Int32.TryParse(\"\", &n); n + 1 }", "43", "49")]
    [InlineData("if x != null { if c { x = null; return 1 }; x.Length }", "47 <- 4 " + XIsVar)]
    [InlineData("if x != null { if c { x = null } else { x.Length }; x.Length }", "43 <- 4 " + XIsVar, "55")]
    [InlineData("if x != null { while c { x.Length }; x.Length }", "28 <- 4 " + XIsVar, "40 <- 4 " + XIsVar)]
    [InlineData("if x != null { while c { do { x.Length } while c; x = null }; x.Length }", "33", "65")]
    [InlineData("if x != null { for k in 0...2 { x.Length; h.S = null }; x = null }", "35 <- 4 " + XIsVar)]
    [InlineData("while c { if x != null { x.Length; x = null } }", "28 <- 14 " + XIsVar)]
    [InlineData("if list[i] is Dog { i.ToString(); sum++; list[i].Bark(1) }", "50 <- 4 list[i]: it is an indexed value")]
    [InlineData("if list[sum] is Dog { sum++; list[sum].Bark(1) }", "40")]
    [InlineData("if h.S != null { h.S = null; h.S.Length }", "34")]
    [InlineData("if list[0] is Dog { list[0] = 1; list[0].Bark(1) }", "42")]
    [InlineData("if list[0] is Dog { while c { list[0].Bark(1); list[0] = 1 } }", "39")]
    [InlineData("var all = list.ToArray(); if all[0] is Dog { all[1] = 1; all[0].Bark(1) }", "65")]
    [InlineData("if x != null { for k in 0...2 { x = null }; x.Length }", "47")]
    [InlineData("if x != null { try { x = null } catch e: System.Exception { }; x.Length }", "66")]
    [InlineData("if x != null { try { One(\"\"); x = null } catch { x.Length } }", "52")]
    [InlineData("if x != null { try { One(\"\"); y = null } catch { x.Length } }", "52 <- 4 " + XIsVar)]
    [InlineData("if x != null { try { One(\"\") } catch { x = null } finally { x.Length } }", "63")]
    [InlineData("if x != null { try { One(\"\") } catch { y = null } finally { x.Length } }", "63 <- 4 " + XIsVar)]
    [InlineData("if x != null { try { One(\"\") } finally { x = null }; x.Length }", "56")]
    [InlineData("if x != null { func G() { x = null }; x.Length }", "16", "41")]
    [InlineData("if x != null { for k in 0...2 { y = null }; x.Length }", "47 <- 4 " + XIsVar)]
    public void AssignedValue_IsNotNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    /// <summary>
    /// A copy would not help, so nothing is said.
    /// </summary>
    [Theory]
    [InlineData("if a != null { a.Length }", "18")]
    [InlineData("if a is Aging && a is Aged { a.Years = 1; a.Years }", "32", "45 <- 18 " + AIsVar)]
    [InlineData("if a is String { a[0] = 1; a?[0] = 1 }", "19", "29")]
    [InlineData("if a is System.Collections.Specialized.BitVector32 { a[1] = true; a?[1] = true }", "55", "68")]
    [InlineData("if a is Bits { a.C[1] = true }; if a is Bitty { a.T[0] = 1 }", "18", "51")]
    [InlineData("if a is Int? { a.ToString() }", "18")]
    [InlineData("if a is Int? { a[0] }", "17")]
    [InlineData("if a !is Point? { } else { a.X; a.X = 1; a.Stay(); a.Wrong }", "30", "35", "44", "54")]
    [InlineData("when a { !is Int? -> { }; in 1...3 -> { }; else -> { } }", "27")]
    [InlineData("if a is Dog { a.Bark(c) }", "17 <- 4 " + AIsVar)]
    [InlineData("if x != null { Two(x, 1); One(1) }", "16", "31")]
    [InlineData("if n != null { n += 1; n++ }", "18", "25")]
    [InlineData("if x === null { return 1 }; x.Length", "6", "31")]
    [InlineData("if x == null { retrun }; x.Length", "16", "28")]
    [InlineData("if a !is Wrong { return 1 }; a.Bark(1)", "10", "32")]
    [InlineData("if a is Wrong? { } else { a.ToString() }", "9", "29")]
    [InlineData("when n { in 1...3 -> { }; else -> { let m: Int = n } }", "10", "50")]
    [InlineData("while true { if x != null { One(x) } }; x.Length", "33 <- 17 " + XIsVar, "43")]
    [InlineData("when n { in 1...3 -> { }; else -> n + 1 }", "10", "37")]
    [InlineData("if x?.Length != null { x.Length }", "26")]
    [InlineData("let t = x != null; if t { x.Length }", "29")]
    [InlineData("if h.P != null { h.P.X = 1; h.P.Go(); h.P.In.V = 1; h.P.In.Up() }", "18", "29", "39", "53")]
    [InlineData("if h.P != null { let v = h.P.X; h.P.Stay() }", "30 <- 4 h.P: 'P' is declared with 'var'", "37 <- 4 h.P: 'P' is declared with 'var'")]
    [InlineData("if a is Dog { a.Tag = \"\"; a.Age = 1; a.Tag }", "17", "29 <- 4 " + AIsVar, "40 <- 4 " + AIsVar)]
    [InlineData("if a is String { a.Length = 1 }", "20")]
    [InlineData("if a is Holder { a.Fixed.V = 1; a.Fixed.Up(); a.Free.V = 1; a.Free.Up(); a.Fixed.V }",
        "20", "35", "49 <- 4 " + AIsVar, "63 <- 4 " + AIsVar, "76 <- 4 " + AIsVar)]
    public void UseThatACopyDoesNotAllow_IsNotNoted(string statements, params string[] expected) => AssertNotes(statements, expected);

    /// <summary>
    /// A <c>self</c> that is not written is not the first part of the value.
    /// </summary>
    [Fact]
    public void PropertyOfSelf_IsNotedForWhatIsWritten()
        => AssertErrors("""
            struct S(let Name: String?, var Nick: String?) {
                mutating func F() { if Nick != null { Nick.Length }; if self.Nick != null { self.Nick.Length } }
            }
            class C { var P: String? = null
                get() { if field != null { field.Length; P.Length }; return field } }
            func Main() { }
            """,
            MayBeNull(2, 48) + Note(2, 28, "Nick", "'Nick' is declared with 'var'"),
            MayBeNull(2, 91) + Note(2, 61, "self.Nick", "'self' can change here"),
            MayBeNull(5, 38) + Note(5, 16, "field", "'P' has a custom getter"),
            MayBeNull(5, 48).Replace(" or '!!'", ", '!!' or copy it into a 'let' local and check the copy", StringComparison.Ordinal));

    /// <summary>
    /// Where only an expression can be, no local can be declared before it. There can be one in a body, an <c>init</c> block and an accessor.
    /// </summary>
    [Fact]
    public void TestWhereThereCanBeNoLocal_IsNotedWithoutTheAdvice()
        => AssertErrors("""
            var T: String? = null
            let L: Int = T != null ? T.Length : 0
            func F(n: Int = T != null ? T.Length : 0): Int = T != null ? T.Length : 0
            open class B(let N: Int) { var W: Int = T != null ? T.Length : 0 }
            class C : B(T != null ? T.Length : 0)
            class D : B { init() : super(T != null ? T.Length : 0) { T != null ? T.Length : 0 } }
            class E(let N: Int) { init() : self(T != null ? T.Length : 0) { } }
            class G { init { T != null ? T.Length : 0 }; var N: Int
                get() { return T != null ? T.Length : 0 } }
            func Main() { }
            """,
            MayBeNull(2, 28) + NoteOnT(2, 14),
            MayBeNull(3, 31) + NoteOnT(3, 17),
            MayBeNull(3, 64) + NoteOnT(3, 50) + Advice,
            MayBeNull(4, 55) + NoteOnT(4, 41),
            MayBeNull(5, 27) + NoteOnT(5, 13),
            MayBeNull(6, 44) + NoteOnT(6, 30),
            MayBeNull(6, 72) + NoteOnT(6, 58) + Advice,
            MayBeNull(7, 51) + NoteOnT(7, 37),
            MayBeNull(8, 32) + NoteOnT(8, 18) + Advice,
            MayBeNull(9, 34) + NoteOnT(9, 20) + Advice);

    /// <summary>
    /// A property, an indexer and a member of a <c>let</c> copy of a struct cannot be passed with <c>&amp;</c>, but an element of an array can.
    /// </summary>
    [Fact]
    public void MemberAfterAmpersand_IsNotedOnlyIfThatOfACopyIsAVariable()
        => AssertErrors("""
            class Page(var Size: Int)
            struct Box(var N: Int); class H(var S: System.Text.StringBuilder?)
            var P: Page? = null; var B: Box? = null; var T = P?.ToString()?.ToCharArray()
            func Main() {
                if P != null { Int.TryParse("3", &P.Size) }
                if B != null { Int.TryParse("3", &B.N) }
                if T != null { Char.TryParse("3", &T[0]) }
                let h = H(null); if h.S != null { Char.TryParse("3", &h.S[0]) }
                if h.S != null { h.S[0] = 'a' }
            }
            """,
            "SILK2351 5:41: Cannot use 'Size' on a value of type 'Page?' because it may be null; use '?.' or '!!'",
            "SILK2351 6:41: Cannot use 'N' on a value of type 'Box?' because it may be null; use '?.' or '!!'",
            $"SILK2352 7:40: Cannot index a value of type 'Array<Char>?' because it may be null; use '?[' or '!!'{NoteOnT(7, 8)}{Advice}",
            "SILK2352 8:59: Cannot index a value of type 'StringBuilder?' because it may be null; use '?[' or '!!'",
            $"SILK2352 9:22: Cannot index a value of type 'StringBuilder?' because it may be null; use '?[' or '!!'{Note(9, 8, "h.S", "'S' is declared with 'var'")}");

    private const string Advice = "; copy it into a 'let' local and check the copy";

    private static string NoteOnT(int line, int column) => $"\n{line}:{column}: 'T' is not smart-cast because 'T' is declared with 'var'";

    private static string MayBeNull(int line, int column)
        => $"SILK2351 {line}:{column}: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.' or '!!'";

    private static string Note(int line, int column, string value, string reason)
        => $"\n{line}:{column}: '{value}' is not smart-cast because {reason}{Advice}";
}
