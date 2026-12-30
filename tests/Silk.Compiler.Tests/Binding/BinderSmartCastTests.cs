using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Smart casts in the branches of a conditional and in the right operand of <c>&amp;&amp;</c> and <c>||</c>: which
/// type a tested variable has there, and what is reported about it.
/// </summary>
public sealed class BinderSmartCastTests
{
    private const string Declarations = """
        interface Shape { func Area(): Int }; interface Named { func Tag(): Int }
        open class Animal(let Id: Int); class Dog(id: Int) : Animal(id) { func Bark() { } }; class Cat(id: Int) : Animal(id)
        struct Tile(var Side: Int) : Shape { override func Area(): Int = Side; mutating func Grow() { Side += 1 } }
        class Square(let Side: Int) : Shape { override func Area(): Int = Side }; class Plate : Shape, Named { override func Area(): Int = 1; override func Named.Tag(): Int = 2 }
        struct Hidden(let Side: Int) : Named { override func Named.Tag(): Int = Side }
        func F(c: Bool, v: Any?, any: Any, s: String?, n: Int?, animal: Animal, tile: Tile?, shape: Shape?, solid: Shape, named: Named?) {
        """;

    /// <summary>
    /// Asserts the errors of <paramref name="statements"/>, which start line 7.
    /// </summary>
    private static void AssertErrorsIn(string statements, params string[] expected)
        => AssertErrors($"{Declarations}\n{statements} }}\nfunc Main() {{ }}", expected);

    private static string MayBeNull(int column, string member, string type)
        => $"SILK2351 7:{column}: Cannot use '{member}' on a value of type '{type}' because it may be null; use '?.', '!!' or check for null first";

    /// <summary>
    /// Gets the type of <paramref name="variable"/> where <paramref name="condition"/> is true and where it is false.
    /// </summary>
    private static (string WhenTrue, string WhenFalse) TypesAfter(string condition, string variable)
    {
        var (program, diagnostics, _) = Analyze($"{Declarations}\nif {condition} {{ let x = {variable} }} else {{ let x = {variable} }} }}\nfunc Main() {{ }}");
        Assert.DoesNotContain(diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(program.Functions.Single(static function => function.Symbol.Name == "F").Block.Statements));
        var branches = Assert.IsType<BoundIfExpression>(statement.Expression);
        return (TypeIn(branches.Then), TypeIn(branches.Else));

        static string TypeIn(BoundExpression? branch)
            => Assert.IsType<BoundVariableDeclaration>(Assert.Single(Assert.IsType<BoundBlockExpression>(branch).Statements)).Variable.Type.Name;
    }

    [Theory]
    [InlineData("s != null", "s", "String", "String?")]
    [InlineData("null != s", "s", "String", "String?")]
    [InlineData("s == null", "s", "String?", "String")]
    [InlineData("null == n", "n", "Int?", "Int")]
    [InlineData("shape !== null", "shape", "Shape", "Shape?")]
    [InlineData("null === shape", "shape", "Shape?", "Shape")]
    [InlineData("v is Int", "v", "Int", "Any?")]
    [InlineData("v !is Tile", "v", "Any?", "Tile")]
    [InlineData("v is Any", "v", "Any", "Any?")]
    [InlineData("v is Int?", "v", "Int?", "Any")]
    [InlineData("v !is String?", "v", "Any", "String?")]
    [InlineData("any is Int?", "any", "Int", "Any")]
    [InlineData("s is String", "s", "String", "String?")]
    [InlineData("tile is Shape", "tile", "Tile", "Tile?")]
    [InlineData("animal is Dog", "animal", "Dog", "Animal")]
    [InlineData("animal is Any", "animal", "Animal", "Animal")]
    [InlineData("s == \"a\"", "s", "String", "String?")]
    [InlineData("\"a\" != s", "s", "String?", "String")]
    [InlineData("s == \"a$c\"", "s", "String", "String?")]
    [InlineData("n == 5L", "n", "Int", "Int?")]
    [InlineData("'a' == n", "n", "Int", "Int?")]
    [InlineData("n != System.Double.NaN", "n", "Int?", "Int")]
    [InlineData("n == any", "n", "Int", "Int?")]
    [InlineData("v == \"a\"", "v", "Any", "Any?")]
    [InlineData("v == 1", "v", "Any", "Any?")]
    [InlineData("any == v", "v", "Any", "Any?")]
    [InlineData("v == n", "v", "Any?", "Any?")]
    [InlineData("s == (\"a\" as String?)", "s", "String?", "String?")]
    [InlineData("tile == Tile(1)", "tile", "Tile", "Tile?")]
    [InlineData("shape === solid", "shape", "Shape", "Shape?")]
    [InlineData("solid !== shape", "shape", "Shape?", "Shape")]
    public void Test_ProvesAType(string condition, string variable, string whenTrue, string whenFalse)
        => Assert.Equal((whenTrue, whenFalse), TypesAfter(condition, variable));

    [Theory]
    [InlineData("(s != null)", "String", "String?")]
    [InlineData("!(s != null)", "String?", "String")]
    [InlineData("!(!(s == null))", "String?", "String")]
    [InlineData("s != null && c", "String", "String?")]
    [InlineData("c && s != null", "String", "String?")]
    [InlineData("s == null || c", "String?", "String")]
    [InlineData("s == null && c", "String?", "String?")]
    [InlineData("s != null || c", "String?", "String?")]
    [InlineData("c && (c || s == null)", "String?", "String?")]
    [InlineData("!(s == null || c) && c", "String", "String?")]
    [InlineData("!(c && s != null)", "String?", "String")]
    [InlineData("s != null && c || s != null", "String", "String?")]
    [InlineData("(s == null || c) && s == null", "String?", "String")]
    [InlineData("!(s == \"a\")", "String?", "String")]
    [InlineData("s == \"a\" && c", "String", "String?")]
    [InlineData("s == \"a\" || s == \"b\"", "String", "String?")]
    [InlineData("s == \"a\" || c", "String?", "String?")]
    [InlineData("s != \"a\" && s != \"b\"", "String?", "String")]
    [InlineData("v != null && s == v", "String", "String?")]
    [InlineData("(s == \"a\") == true", "String?", "String?")]
    [InlineData("c ? s == \"a\" : false", "String?", "String?")]
    [InlineData("s?.Length == 1", "String?", "String?")]
    [InlineData("(s ?? \"b\") == \"a\"", "String?", "String?")]
    [InlineData("(c as Bool?)!! && s != null", "String", "String?")]
    [InlineData("(s != null)!!", "String?", "String?")]
    [InlineData("(s != null) as Bool", "String?", "String?")]
    [InlineData("(s != null) as? Bool ?? false", "String?", "String?")]
    [InlineData("(s != null) ?? false", "String?", "String?")]
    public void Conditions_Combine(string condition, string whenTrue, string whenFalse)
        => Assert.Equal((whenTrue, whenFalse), TypesAfter(condition, "s"));

    /// <summary>
    /// Several paths prove only what each of them does, and no base type that no test names.
    /// </summary>
    [Theory]
    [InlineData("v is Square || v is Tile", "Any")]
    [InlineData("v is Shape || v is Square", "Shape")]
    [InlineData("v is Dog || v is Animal", "Animal")]
    [InlineData("v is Int? || v is Int", "Int?")]
    [InlineData("v is Int? || v != null", "Any?")]
    [InlineData("v is Shape && (v is Square || v is Tile)", "Shape")]
    [InlineData("v is Animal && v is Dog", "Dog")]
    [InlineData("v is Dog && v is Animal", "Dog")]
    [InlineData("v is Int? && v != null", "Int")]
    [InlineData("v != null && v is Int?", "Int")]
    public void SeveralTests_ProveWhatTheyShare(string condition, string type) => Assert.Equal(type, TypesAfter(condition, "v").WhenTrue);

    /// <summary>
    /// The inferred type is the one tested last of those that no other one derives from.
    /// </summary>
    [Theory]
    [InlineData("solid is Named", "solid", "Named")]
    [InlineData("shape is Named", "shape", "Named")]
    [InlineData("shape is Named?", "shape", "Named?")]
    [InlineData("v is Named? && v is Shape?", "v", "Shape?")]
    [InlineData("v is Named? && v is Shape", "v", "Shape")]
    [InlineData("v is Shape && v is Named? && v != null", "v", "Named")]
    [InlineData("v is Shape && v is Named && v is Shape", "v", "Shape")]
    [InlineData("v is Shape && v is Named && v is Plate", "v", "Plate")]
    [InlineData("v is Plate && v is Named && v is Shape", "v", "Plate")]
    [InlineData("v is Shape && v is Named && v is Any", "v", "Named")]
    [InlineData("solid is Named && solid is Shape", "solid", "Shape")]
    [InlineData("shape is Named && shape is Any", "shape", "Named")]
    [InlineData("(v is Shape && v is Named) || (v is Named && v is Shape)", "v", "Named")]
    [InlineData("v is Shape && v is Named && (c || v is Shape)", "v", "Named")]
    [InlineData("v is Shape && v is Named && (v is Shape || c)", "v", "Named")]
    [InlineData("v is Shape && v is Named && (c ? v is Shape : (v is Shape && c))", "v", "Named")]
    [InlineData("(v is Shape && v is Named) || v is Plate", "v", "Named")]
    [InlineData("(v is Shape && v is Named) || v is Shape", "v", "Shape")]
    public void SeveralTests_AddUp(string condition, string variable, string type) => Assert.Equal(type, TypesAfter(condition, variable).WhenTrue);

    [Theory]
    [InlineData("Print(s != null && s.Length > 5); Print(s == null || s.Length == 0)")]
    [InlineData("let a: Int = s != null ? s.Length : 0; let b: Int = if n == null { 0 } else { n }")]
    [InlineData("if c { } else if s == null { } else if s.Length > 1 { s.ToUpper() } else { s.ToLower() }")]
    [InlineData("let t = v is Tile ? v.Side : v is String ? v.Length : 0; let u: String = \"${s != null ? s.Length : n != null ? -n : 0}\"")]
    [InlineData("if s != null { while c { s.Length }; for i in 0..<s.Length { s[i] }; when { c -> s.Length; else -> { s.Length } } }")]
    [InlineData("let x: Int?\nif c { x = 1 } else { x = null }\nif x != null { let y: Int = x }")]
    [InlineData("if tile != null { let a: Shape = tile; let b: Any = tile; let d = tile.Copy(Side: 2) == tile; animal === animal }")]
    public void NarrowedValue_IsUsedAsItsType(string statements) => AssertErrorsIn(statements);

    /// <summary>
    /// Gets the type of <paramref name="variable"/> after <paramref name="statements"/>, which are followed by a loop if
    /// <paramref name="isInLoop"/> says that they are in one.
    /// </summary>
    private static string TypeAfter(string statements, string variable, bool isInLoop = false)
    {
        var body = $"{statements}\nlet after = {variable}";
        var (program, diagnostics, _) = Analyze($"{Declarations}\n{(isInLoop ? $"outer@ while c {{ while c {{\n{body} }} }}" : body)} }}\nfunc Main() {{ }}");
        Assert.DoesNotContain(diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error && diagnostic.Descriptor != DiagnosticDescriptors.Binder.UnreachableCode);
        IEnumerable<BoundStatement> bound = program.Functions.Single(static function => function.Symbol.Name == "F").Block.Statements;
        while (bound.Last() is BoundWhileStatement { Body: BoundBlockStatement { Statements: var inner } })
            bound = inner;
        return Assert.IsType<BoundVariableDeclaration>(bound.Last()).Variable.Type.Name;
    }

    /// <summary>
    /// A test holds after a branch if the paths on which it fails leave.
    /// </summary>
    [Theory]
    [InlineData("if s == null { return }", "s", "String")]
    [InlineData("if s != null { } else { return }", "s", "String")]
    [InlineData("if s != null { return }", "s", "String?")]
    [InlineData("if v !is Dog { return }", "v", "Dog")]
    [InlineData("if v is Int? { return }", "v", "Any")]
    [InlineData("if s == null || s.Length == 0 { return }", "s", "String")]
    [InlineData("if s == null && c { return }", "s", "String?")]
    [InlineData("if s != \"a\" && s != \"b\" { return }", "s", "String")]
    [InlineData("if s == \"a\" { return }", "s", "String?")]
    [InlineData("when s { \"a\", \"b\" -> { }; else -> return }", "s", "String")]
    [InlineData("if s == null { Print(1); return; Print(2) }", "s", "String")]
    [InlineData("if s == null { if c { return } else { return } }", "s", "String")]
    [InlineData("if s == null { if c { return } }", "s", "String?")]
    [InlineData("if s == null { if c { return } else if any == s { return } else { } }", "s", "String?")]
    [InlineData("if s == null { when { c -> return; else -> { return } } }", "s", "String")]
    [InlineData("if s == null { when c { true -> return; false -> return } }", "s", "String")]
    [InlineData("if s == null { when { c -> return } }", "s", "String?")]
    [InlineData("if s == null { when { c -> return; else -> Print(1) } }", "s", "String?")]
    [InlineData("if s == null { c ? return : return }", "s", "String")]
    [InlineData("if s == null { while true { } }", "s", "String")]
    [InlineData("if s == null { while true { return; break } }", "s", "String")]
    [InlineData("if s == null { while true { while c { break }; if c { continue } } }", "s", "String")]
    [InlineData("if s == null { while true { if c { break } } }", "s", "String?")]
    [InlineData("if s == null { loop@ while true { while c { break@loop } } }", "s", "String?")]
    [InlineData("if s == null { while c { return } }", "s", "String?")]
    [InlineData("if s == null { for i in 0...3 { return } }", "s", "String?")]
    [InlineData("if s == null { do { return } while c }", "s", "String")]
    [InlineData("if s == null { do { } while true }", "s", "String")]
    [InlineData("if s == null { do { if c { continue }; return } while c }", "s", "String?")]
    [InlineData("if s == null { do { if c { break }; return } while c }", "s", "String?")]
    [InlineData("if s == null { let x: Int = n ?? return }", "s", "String?")]
    [InlineData("if s == null { let x: Int = c ? return : return }", "s", "String")]
    public void EarlyExit_ProvesTheOppositeAfterIt(string statements, string variable, string type)
        => Assert.Equal(type, TypeAfter(statements, variable));

    /// <summary>
    /// The literals <c>true</c> and <c>false</c> never have the other value, so a path that needs it proves nothing and takes nothing
    /// away.
    /// </summary>
    [Theory]
    [InlineData("if s != null || false { } else { return }", "String")]
    [InlineData("if s == null && true { return }", "String")]
    [InlineData("if true && s == null { return }", "String")]
    [InlineData("if false || (s == null) { return }", "String")]
    [InlineData("if s == null && !false { return }", "String")]
    [InlineData("if s == null && !(c && false) { return }", "String")]
    [InlineData("if true { if s == null { return } }", "String")]
    [InlineData("if (true) { s!! }", "String")]
    [InlineData("if false { } else { s!! }", "String")]
    [InlineData("if c || true { s!! }", "String")]
    [InlineData("if s == null { if true { return } }", "String")]
    [InlineData("if s == null { if !true { } else { return } }", "String")]
    [InlineData("if c { if true { return } } else { s!! }", "String")]
    [InlineData("if c { if tile?.Copy(Side: n!!) == (true ? return : Tile(1)) { } } else { s!! }", "String")]
    [InlineData("var w = s; if c { if true { return }; if w == null { } } else { s!! }", "String")]
    [InlineData("let x = true ? s!! : \"\"", "String")]
    [InlineData("let x = s == null ? (false ? 1 : return) : 2", "String")]
    [InlineData("let x = true && s!!.Length > 1", "String")]
    [InlineData("let x = false || s!!.Length > 1", "String")]
    [InlineData("when { true -> s!!; else -> { } }", "String")]
    [InlineData("when { s == null -> { if true { return } }; true -> { } }", "String")]
    [InlineData("when { false, s != null -> { }; else -> return }", "String")]
    [InlineData("while s == null && true { }", "String")]
    [InlineData("while c || true { if s != null { break } }", "String")]
    [InlineData("while true { if false { break }; if s != null { break } }", "String")]
    [InlineData("do { s!! } while false", "String")]
    [InlineData("do { } while s == null || false", "String")]
    [InlineData("if s == null { do { if false { break }; return } while c }", "String")]
    // The value can still be null where no literal rules it out.
    [InlineData("if s != null || true { } else { return }", "String?")]
    [InlineData("if s == null && false { return }", "String?")]
    [InlineData("if false && s == null { return }", "String?")]
    [InlineData("if true || s == null { } else { return }", "String?")]
    [InlineData("if false { if s == null { return } }", "String?")]
    [InlineData("if true { } else { s!! }", "String?")]
    [InlineData("if c && true { s!! }", "String?")]
    [InlineData("if s == null { if false { return } }", "String?")]
    [InlineData("if s == null { if c || false { return } }", "String?")]
    [InlineData("let x = false ? s!! : \"\"", "String?")]
    [InlineData("let x = true || s!!.Length > 1", "String?")]
    [InlineData("let x = false && s!!.Length > 1", "String?")]
    [InlineData("when { false -> s!!; else -> { } }", "String?")]
    [InlineData("when { c -> { }; true -> s!! }", "String?")]
    [InlineData("when { true, s != null -> { }; else -> return }", "String?")]
    [InlineData("if (c ? c as Bool? : null) ?? true { s!! }", "String?")]
    [InlineData("while false { s!! }", "String?")]
    [InlineData("while s == null && false { }", "String?")]
    [InlineData("while true { if true { break }; if s != null { break } }", "String?")]
    [InlineData("do { if c { continue }; s!! } while false", "String?")]
    // Only the literals count, and not other conditions that always have one value.
    [InlineData("let yes = true; if yes { s!! }", "String?")]
    [InlineData("if 1 > 0 { s!! }", "String?")]
    [InlineData("if true == true { s!! }", "String?")]
    [InlineData("if true as Bool { s!! }", "String?")]
    [InlineData("if true!! { s!! }", "String?")]
    [InlineData("if (c ? true : true) { s!! }", "String?")]
    // The code that a literal rules out is checked like any other.
    [InlineData("if true { return }", "String?")]
    [InlineData("if true { return }; if s == null { return }", "String")]
    [InlineData("if true { return }; if s == null && true { return }", "String")]
    [InlineData("if true { return }; if s == null && false { return }", "String?")]
    [InlineData("if true { return }; if c { s!! }", "String?")]
    public void LiteralCondition_NeverHasTheOtherValue(string statements, string type) => Assert.Equal(type, TypeAfter(statements, "s"));

    /// <summary>
    /// The code that a literal rules out has the errors and warnings of any other.
    /// </summary>
    [Fact]
    public void CodeThatALiteralRulesOut_IsChecked()
    {
        AssertErrorsIn("if false { s.Length }", MayBeNull(14, "Length", "String?"));
        AssertErrorsIn("if true || s.Length > 1 { }", MayBeNull(14, "Length", "String?"));
        AssertErrorsIn("if s != null || true { } else { s.Length }", MayBeNull(35, "Length", "String?"));
        AssertErrorsIn("if false { if s != null || false { s.Length } else { s.Length } }", MayBeNull(56, "Length", "String?"));
        AssertErrorsIn("while true { if false { if s == null { continue }; s.Length }; s.Length }", MayBeNull(66, "Length", "String?"));
    }

    /// <summary>
    /// Code with an error in a branch that always runs may have been meant to leave, and then no path goes on.
    /// </summary>
    [Fact]
    public void ErrorInABranchThatAlwaysRuns_CausesNoOthers()
    {
        const string Error = "SILK2001 7:{0}: The name 'retrun' does not exist in the current context";
        AssertErrorsIn("if s == null || true { retrun }; s.Length", string.Format(null, Error, 24));
        AssertErrorsIn("if true { retrun; s!! }; s.Length", string.Format(null, Error, 11));
        AssertErrorsIn("if s == null { if true { retrun } }; s.Length", string.Format(null, Error, 26));
        AssertErrorsIn("if false { retrun } else { s!! }; s.Length; s.Wrong", string.Format(null, Error, 12), "SILK2065 7:47: The type 'String' has no member named 'Wrong'");
    }

    /// <summary>
    /// What a literal helps to prove counts as any other test does, so an operator for null is not needed after it.
    /// </summary>
    [Fact]
    public void OperatorForNull_IsNotNeededWhereALiteralHelpsToProveThat()
        => Assert.Equal(["SILK2361"], Analyze($"{Declarations}\nif s == null && true {{ return }}; Print(s?.Length) }}\nfunc Main() {{ }}").Diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id));

    [Theory]
    [InlineData("if s == null { break }", "String")]
    [InlineData("if s == null { continue }", "String")]
    [InlineData("if s == null { break@outer }", "String")]
    [InlineData("if s == null { if c { continue@outer } else { return } }", "String")]
    [InlineData("while c { if s == null { break } }", "String?")]
    public void JumpInALoop_IsAnExit(string statements, string type) => Assert.Equal(type, TypeAfter(statements, "s", isInLoop: true));

    /// <summary>
    /// Where paths meet, only what all of them prove holds.
    /// </summary>
    [Theory]
    [InlineData("if c { if s == null { return } } else if s == null { return }", "s", "String")]
    [InlineData("if c { if s == null { return } } else { }", "s", "String?")]
    [InlineData("if c { if s == null { return } }", "s", "String?")]
    [InlineData("if c { if v !is Square { return } } else { if v !is Shape { return } }", "v", "Shape")]
    [InlineData("if c { if v !is Square { return } } else { if v !is Dog { return } }", "v", "Any")]
    [InlineData("if s == null { return }; if c { Print(1) } else { Print(2) }; while c { }; for i in 0...3 { }", "s", "String")]
    [InlineData("when { c -> { if s == null { return } }; any == n -> return; else -> { if s == null { return } } }", "s", "String")]
    [InlineData("when { c -> { if s == null { return } }; else -> { } }", "s", "String?")]
    [InlineData("when { c -> { if s == null { return } } }", "s", "String?")]
    [InlineData("when c { true -> { if s == null { return } }; false -> { if s == null { return } } }", "s", "String")]
    public void BranchPoint_KeepsWhatEveryPathProves(string statements, string variable, string type)
        => Assert.Equal(type, TypeAfter(statements, variable));

    /// <summary>
    /// An exit may be part of an expression, some of which may not run.
    /// </summary>
    [Theory]
    [InlineData("let x = s == null ? return : s.Length", "String")]
    [InlineData("Print(1 + (if s == null { return } else { 2 }))", "String")]
    [InlineData("let x = if c { if s == null { return }; 1 } else { return }", "String")]
    [InlineData("if (s == null ? return : c) { Print(s.Length) }", "String")]
    [InlineData("when (s == null ? return : 1) { 1 -> Print(s.Length); else -> { } }", "String")]
    [InlineData("let x = c && (s == null ? return : true)", "String?")]
    [InlineData("let x = n ?? (s == null ? return : 1)", "String?")]
    [InlineData("tile?.Copy(Side: s == null ? return : 1)", "String?")]
    [InlineData("(s == null ? return : tile)?.Side", "String")]
    public void ExitInAnExpression_Counts(string statements, string type) => Assert.Equal(type, TypeAfter(statements, "s"));

    /// <summary>
    /// <c>x!!</c>, <c>x as T</c> and <c>x ?? return</c> prove a type once they complete.
    /// </summary>
    [Theory]
    [InlineData("s!!", "s", "String")]
    [InlineData("Print((s)!!.Length)", "s", "String")]
    [InlineData("let x = n!! + 1", "n", "Int")]
    [InlineData("animal as Dog", "animal", "Dog")]
    [InlineData("v as Int?", "v", "Int?")]
    [InlineData("v as Any", "v", "Any")]
    [InlineData("animal as Any", "animal", "Animal")]
    [InlineData("(v as Animal?)!!", "v", "Animal?")]
    [InlineData("v as? Dog", "v", "Any?")]
    [InlineData("let x = s ?? return", "s", "String")]
    [InlineData("while true { if (s ?? return) == \"\" { break } }", "s", "String")]
    [InlineData("if c { while true { if (s ?? return) == null { break } } } else { v!! }", "v", "Any?")]
    [InlineData("if c { while true { if ((null as Bool?) ?? return) && c { break } } } else { v!! }", "v", "Any?")]
    [InlineData("let x = 1 + (n ?? (if c { return } else { return }))", "n", "Int")]
    [InlineData("let x = s ?? \"\"", "s", "String?")]
    [InlineData("let x = s ?? (c ? return : \"\")", "s", "String?")]
    [InlineData("let x = v as? Dog ?? return", "v", "Any?")]
    [InlineData("if c { s!! } else { if s == null { return } }", "s", "String")]
    [InlineData("let x = c && s!!.Length > 1", "s", "String?")]
    [InlineData("let x = s != null || s!!.Length > 1", "s", "String")]
    [InlineData("tile?.Copy(Side: n!!)", "n", "Int?")]
    [InlineData("var x = 1; x += n!!", "n", "Int")]
    [InlineData("let x = \"${s!!}\"", "s", "String")]
    [InlineData("for i in 0...n!! { }", "n", "Int")]
    [InlineData("for i in 0...1 { n!! }", "n", "Int?")]
    [InlineData("when s!! { \"\" -> { }; else -> { } }", "s", "String")]
    [InlineData("when { s!!.Length > 1 -> { }; c -> { } }", "s", "String")]
    [InlineData("when { c -> { }; s!!.Length > 1 -> { } }", "s", "String?")]
    [InlineData("when { c -> return; s!!.Length > 1 -> { }; else -> { } }", "s", "String")]
    [InlineData("when 1 { n!! -> { }; in 0...3 -> { } }", "n", "Int")]
    [InlineData("when 1 { in 0...n!! -> { } }", "n", "Int")]
    public void Assertion_ProvesATypeAfterIt(string statements, string variable, string type)
        => Assert.Equal(type, TypeAfter(statements, variable));

    /// <summary>
    /// What an operand proves holds in those that are evaluated after it, also while an overload is chosen.
    /// </summary>
    [Theory]
    [InlineData("let a = s!!.Length + s.Length")]
    [InlineData("let a = s!! == s.ToUpper()")]
    [InlineData("let a: Bool = s!!.Length > 1 && s.Length > 1")]
    [InlineData("let a = \"${s!!} ${s.Length}\"")]
    [InlineData("let a = s!![s.Length - 1]")]
    [InlineData("s!!.Substring(s.Length).Substring(s.Length)")]
    [InlineData("Math.Max(n!!, n + 1)")]
    [InlineData("Math.Max(c ? n!! : return, n + 1); String.Concat(s!!, s.Length > 1 ? s : s.ToUpper())")]
    [InlineData("String.Equals(\"\", s ?? return, .Ordinal); String.Compare(s, s, .Ordinal)")]
    [InlineData("Math.Max(c ? 1 : 2, Math.Max(n!!, n > 1 ? n : 2) + n)")]
    [InlineData("let a: Int = n ?? (s!!.Length + s.Length)")]
    [InlineData("for i in n!!..<n + 3 { n + i }")]
    [InlineData("when { s!!.Length > 1, s.Length > 2 -> s.Length; s.Length > 3 -> { }; else -> s.Length }")]
    [InlineData("if s!!.Length > 1 { s.Length } else { s.Length }")]
    [InlineData("when s!! { \"\" -> s.Length; else -> s.Length }")]
    [InlineData("let list = String.Concat(\"a\", \"b\").Split(s!![0], s.Length)")]
    [InlineData("var t = Tile(1); t.Side = n!! + n; t.Side += n; let size: Int; size = n")]
    public void Assertion_HoldsInWhatRunsAfterIt(string statements) => AssertErrorsIn(statements);

    private const string Overloads = """
        func Over(a: DayOfWeek, b: Int): String = "day"; func Over(a: Version, b: Int): String = "Int"; func Over(a: Version, b: Int?): String = "Int?"
        func In(a: Version): Int = 1; func In(a: DayOfWeek): Int = 2; func Obj(a: Int, b: Any?): String = "a"; func Obj(a: Int, b: Int?): String = "Int?"
        func V(): Version = Version(1, 0)
        """;

    /// <summary>
    /// While an overload is tried, a member of the expected type has none yet. That says nothing about the arguments after it.
    /// </summary>
    [Theory]
    [InlineData("Over(n == null ? .Parse(\"1.0\") : V(), n)", "b: Int?")]
    [InlineData("Over(if n == null { .Parse(\"1.0\") } else { V() }, n)", "b: Int?")]
    [InlineData("Over(n == null ? .Parse(\"1.0\") : V(), n ?? 3)", "b: Int")]
    [InlineData("Over(n == null ? .Parse(\"1.0\") : V(), Obj(1, n).Length)", "b: Int")]
    [InlineData("Over(n == null ? .Parse(\"1.0\") : V(), if c { n } else { n })", "b: Int?")]
    [InlineData("Obj(n == null ? In(.Parse(\"1.0\")) : 1, n)", "b: Int?")]
    [InlineData("Over(w ?? .Parse(\"4.1\"), w?.Major)", "b: Int?")]
    [InlineData("Over(w ?? .Parse(n!!.ToString()), n)", "b: Int?")]
    [InlineData("Over(.Parse(n!!.ToString()), n)", "b: Int")]
    public void OverloadWithAMemberOfTheExpectedType_IsChosenByTheTypesOfTheOthers(string call, string parameter)
    {
        var program = AssertNoDiagnostics($"import System.Version\n{Overloads}\nfunc F(s: String?, n: Int?, c: Bool, w: Version?) {{ {call} }}\nfunc Main() {{ }}");
        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(program.Functions.Single(static function => function.Symbol.Name == "F").Block.Statements));
        var chosen = Assert.IsType<BoundCallExpression>(statement.Expression).Function.Parameters[1];
        Assert.Equal(parameter, $"{chosen.Name}: {chosen.Type.Name}");
    }

    /// <summary>
    /// An argument can have an error only while an overload is tried. That leaves nothing behind, neither about the arguments after it nor
    /// about the loop around it.
    /// </summary>
    [Theory]
    [InlineData("Over(.Parse(s!!), s.Length); s.Length")]
    [InlineData("if s == null { while true { Over(.Parse(\"1\"), 1) } }; s.Length")]
    [InlineData("if s == null { while true { Over(.Parse(\"1\"), if c { Over(.Parse(\"2\"), 2); 1 } else { 2 }) } }; s.Length")]
    [InlineData("if s == null { while true { Over(.Parse(n!!.ToString()), if c { n + 1; 1 } else { 2 }) } }; s.Length")]
    public void ErrorInATrial_LeavesNothingBehind(string statements)
    {
        var program = AssertNoDiagnostics($$"""
            import System.Version
            {{Overloads}}
            func F(s: String?, n: Int?, c: Bool) { {{statements}} }
            func Main() { }
            """);
        var last = Assert.IsType<BoundExpressionStatement>(program.Functions.Single(static function => function.Symbol.Name == "F").Block.Statements[^1]);
        Assert.Equal("Int", last.Expression.Type.Name);
    }

    /// <summary>
    /// A loop keeps what was proved before it. After it holds what each way out proves.
    /// </summary>
    [Theory]
    [InlineData("while true { if s != null { break } }", "String")]
    [InlineData("while true { if s != null { break }; if c { break } }", "String?")]
    [InlineData("while s != null { s.Length }; while s == null { }", "String")]
    [InlineData("while s == null { if c { break } }", "String?")]
    [InlineData("while s != \"a\" { }", "String")]
    [InlineData("while s == \"a\" { s.Length }", "String?")]
    [InlineData("while s == null || c { s?.Length }", "String")]
    [InlineData("while s!!.Length > 1 { s.Length }", "String")]
    [InlineData("while true { while true { if s != null { break } }; s.Length; if c { break } }", "String")]
    [InlineData("a@ while true { while true { if s != null { break@a }; if c { break } } }", "String")]
    [InlineData("a@ while true { while c { if s == null { break@a } }; if s != null { break } }", "String?")]
    [InlineData("for i in 0...3 { if s == null { continue }; s.Length }", "String?")]
    [InlineData("do { s!! } while c", "String")]
    [InlineData("do { if s == null { return } } while s.Length > 1", "String")]
    [InlineData("do { if c { continue }; s!! } while c", "String?")]
    [InlineData("do { if s == null { continue }; return } while c", "String?")]
    [InlineData("do { if s != null { continue }; return } while s.Length > 1", "String")]
    [InlineData("do { if c { break } } while s == null", "String?")]
    [InlineData("s!!; for i in 0...3 { while c { s.Length }; do { s.Length } while s.Length > 1 }", "String")]
    public void Loop_ProvesWhatEveryWayOutDoes(string statements, string type) => Assert.Equal(type, TypeAfter(statements, "s"));

    /// <summary>
    /// Code after a jump never runs, and tests in it count as they would without the jump.
    /// </summary>
    [Fact]
    public void UnreachableCode_KeepsItsSmartCasts()
        => Assert.Equal("String", TypeAfter("return\nif s == null { return }", "s"));

    /// <summary>
    /// In unreachable code, a loop proves what it would if the code could be reached: what each way out of it does.
    /// </summary>
    [Theory]
    [InlineData("return; while true { if s != null { break } }", "String")]
    [InlineData("return; while c || true { if s != null { break } }", "String")]
    [InlineData("return; a@ while true { while true { if s != null { break@a } } }", "String")]
    [InlineData("return; while true { while true { if s != null { break } }; break }", "String")]
    [InlineData("return; while true { if s != null { break }; return; break }", "String")]
    [InlineData("return; while true { while c { return; break }; if s != null { break } }", "String")]
    [InlineData("return; do { if s != null { continue }; return } while c", "String")]
    [InlineData("return; do { if s != null { break }; return } while c", "String")]
    [InlineData("return; if c { while true { if s != null { break } } } else { return }", "String")]
    [InlineData("return; if c { return } else { while true { if s != null { break } } }", "String")]
    [InlineData("return; when { c -> return; else -> { while true { if s != null { break } } } }", "String")]
    [InlineData("return; if s == null { while true { return; break } }", "String")]
    [InlineData("if c { return; while true { if s != null { break } } } else { s!! }", "String")]
    [InlineData("while true { return; if s != null { break } }", "String")]
    [InlineData("while true { return; while true { if s != null { break } }; break }", "String")]
    // A way out proves nothing.
    [InlineData("return; while true { if c { break } }", "String?")]
    [InlineData("return; while true { if s != null { break }; if c { break } }", "String?")]
    [InlineData("return; a@ while true { while true { if s != null { break }; if c { break@a } }; break }", "String?")]
    [InlineData("return; while true { while true { if c { break } }; if s != null { break }; while true { if c { break } }; break }", "String?")]
    [InlineData("return; while true { while c || true { if c { break } }; if s != null { break }; while !false { if c { break } }; break }", "String?")]
    [InlineData("return; while c { if s != null { break } }", "String?")]
    [InlineData("return; while c { return; if s != null { break } }", "String?")]
    [InlineData("return; do { if s != null { continue }; if c { continue }; return } while c", "String?")]
    [InlineData("return; if c { while true { if s != null { break } } }", "String?")]
    [InlineData("return; if c { while true { if s != null { break } } } else { while true { break } }", "String?")]
    // A jump that is never reached is no way out of a loop that is.
    [InlineData("while true { if s != null { break }; if c { return; break } }", "String")]
    [InlineData("while true { if c { break }; if n == 1 { return; while true { if s != null { break } }; break } }", "String?")]
    [InlineData("if c { return; while true { if s != null { break } } }", "String?")]
    [InlineData("while c || true { return; if s != null { break } }", "String?")]
    // The code after this one does not count as unreachable.
    [InlineData("if c { s!!; while c || true { } } else { return }", "String")]
    // Another way out counts too, in whatever order the branches are.
    [InlineData("return; while s == null { if c { break } }", "String?")]
    [InlineData("return; do { if c { break }; return } while s == null", "String?")]
    [InlineData("return; do { if s != null { break }; while true { if c { break } } } while c", "String?")]
    [InlineData("return; do { if s != null { break }; if c { continue }; return } while c", "String?")]
    [InlineData("return; if c { do { if n != null { break }; return } while c } else { s!!; return }", "String?")]
    [InlineData("return; if c { while true { break } } else if s == null { return }", "String?")]
    [InlineData("return; if c { while true { break } } else { do { s!!; if c { break }; return } while c }", "String?")]
    [InlineData("return; when { c -> { while true { break } }; n == 1 -> { s!!; return }; else -> { while true { break } } }", "String?")]
    [InlineData("return; when { c -> { while true { break } }; n == 1 -> { while true { break } }; else -> { s!!; return } }", "String?")]
    [InlineData("return; if c { while true { if false { break } } } else { while true { s!!; break } }", "String")]
    public void LoopInUnreachableCode_ProvesWhatItWouldInOtherCode(string statements, string type) => Assert.Equal(type, TypeAfter(statements, "s"));

    /// <summary>
    /// After <c>x ?? e</c> with an <c>e</c> that leaves, <c>x</c> is not null, also in the right operand of another <c>??</c>, which never
    /// runs.
    /// </summary>
    [Theory]
    [InlineData("let x = (n ?? return) ?? n + 1")]
    [InlineData("let x = ((n ?? return)) ?? (n + 1)")]
    [InlineData("while c { let x = (n ?? break) ?? n + 1 }")]
    [InlineData("while c { let x = (n ?? continue) ?? n + 1 }")]
    [InlineData("let x = (n ?? (c ? return : return)) ?? n + 1")]
    [InlineData("let x = (n ?? if c { return } else { return }) ?? n + 1")]
    [InlineData("let x = (n ?? s?.Length ?? return) ?? (s?.Length ?? 1)")]
    [InlineData("let x = ((n ?? return) ?? n + 1) ?? n + 2")]
    [InlineData("let x = ((n ?? return) ?? return) ?? n + 1")]
    [InlineData("let x = ((n ?? return) as? Int) ?? n + 1")]
    [InlineData("let x = (c ? n ?? return : return) ?? n + 1")]
    [InlineData("let x = (if c { n ?? return } else { n!! }) ?? n + 1")]
    [InlineData("let x = (n ?? return) + n")]
    [InlineData("let x = (n ?? return).CompareTo(n + 1)")]
    [InlineData("let x = ((n ?? return) ?? 1) + n")]
    [InlineData("let x = \"${n ?? return}${n + 1}\"")]
    [InlineData("if (n ?? return) == null { n + 1 }; n + 1")]
    [InlineData("when (n ?? return) { 1 -> n + 1; else -> n + 2 }")]
    public void CoalesceWithAJump_ProvesItsLeftOperandInEverythingAfterIt(string statements)
        => Assert.DoesNotContain(Analyze($"{Declarations}\n{statements} }}\nfunc Main() {{ }}").Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    [Fact]
    public void CoalesceAfterOneWithAJump_IsNotNeeded()
        => Assert.Equal(["SILK2361"], Analyze($"{Declarations}\nlet x = (n ?? return) ?? n + 1 }}\nfunc Main() {{ }}").Diagnostics.Select(static diagnostic => diagnostic.Descriptor.Id));

    /// <summary>
    /// The left operand of a <c>??</c> may still be null in and after another one where the right one can give a value.
    /// </summary>
    [Theory]
    [InlineData("let x = (n ?? s?.Length) ?? n + 1", 31)]
    [InlineData("let x = (n ?? (c ? return : null as Int?)) ?? n + 1", 49)]
    [InlineData("let x = (c ? n ?? return : 1) ?? n + 1", 36)]
    [InlineData("let x = (c ? n ?? return : null as Int?) ?? n + 1", 47)]
    [InlineData("let x = (n ?? n + 1) ?? 1", 17)]
    [InlineData("let x = (n ?? s?.Length ?? return) ?? n + 1", 41)]
    public void CoalesceWithoutAJump_ProvesNothing(string statements, int column)
        => AssertErrorsIn(statements, $"SILK2020 7:{column}: Operator '+' cannot be applied to operands of type 'Int?' and 'Int'\n7:{column - 2}: 'Int?' may be null; use '??' in parentheses, '!!' or check for null first");

    /// <summary>
    /// It is not known what a branch with an error in its exit does, so a variable that it may prove something about causes no
    /// more errors.
    /// </summary>
    [Theory]
    [InlineData("if s == null { throw c }; s.Length", "SILK2367 7:22: Only an exception can be thrown; type 'Bool' does not convert to 'Exception'")]
    [InlineData("if s == null { break }; s.Length", "SILK2039 7:16: 'break' can only be used inside a loop")]
    [InlineData("if v !is Wrong { return }; v.X(1); v()", "SILK2014 7:10: The type 'Wrong' could not be found")]
    [InlineData("if s == null { wrong }; s.Length", "SILK2001 7:16: The name 'wrong' does not exist in the current context")]
    [InlineData("if s == null { retrun -1 }; s.Length", "SILK2001 7:16: The name 'retrun' does not exist in the current context")]
    [InlineData("if s == null { Fail() }; s.Length", "SILK2002 7:16: The function 'Fail' does not exist")]
    [InlineData("let x = if s == null { Fail(1) } else { 1 }; s.Length", "SILK2002 7:24: The function 'Fail' does not exist")]
    [InlineData("if s == null { try { } finally { return } }; s.Length", "SILK2372 7:34: 'return' cannot leave a 'finally' block")]
    [InlineData("s != null || return; s.Length", "SILK2016 7:14: An expression of type 'Nothing' does not produce a value")]
    [InlineData("s == null && return; s.Length", "SILK2016 7:14: An expression of type 'Nothing' does not produce a value")]
    public void ErrorInAnExit_IsReportedOnce(string statements, string error) => AssertErrorsIn(statements, error);

    /// <summary>
    /// An assertion, or a jump out of a loop, that is part of an error may have been meant to prove something.
    /// </summary>
    [Theory]
    [InlineData("n!! = 5; n + 1", "SILK2024 7:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("let l = n as Long; n + 1", "SILK2277 7:11: 'as' does not convert numbers; use '!!.ToLong()' to convert 'Int' to 'Long'")]
    [InlineData("let x = c ? s!! : retrun; s.Length", "SILK2001 7:19: The name 'retrun' does not exist in the current context")]
    [InlineData("when { c -> s!!; else -> retrun }; s.Length", "SILK2001 7:26: The name 'retrun' does not exist in the current context")]
    [InlineData("s as Int; s.X", "SILK2275 7:3: A value of type 'String' can never be a 'Int'")]
    [InlineData("v as Wrong; v.X(1)", "SILK2014 7:6: The type 'Wrong' could not be found")]
    [InlineData("let x = s ?? wrong; s.Length", "SILK2001 7:14: The name 'wrong' does not exist in the current context")]
    [InlineData("Wrong(s!!); s.Length", "SILK2002 7:1: The function 'Wrong' does not exist")]
    [InlineData("solid.Wrong(s!!, n as Int); s.Length + n", "SILK2065 7:7: The type 'Shape' has no member named 'Wrong'")]
    [InlineData("wrong + s!!.Length; s.Length", "SILK2001 7:1: The name 'wrong' does not exist in the current context")]
    [InlineData("let x = try { Wrong(s!!) } finally { }; s.Length", "SILK2002 7:15: The function 'Wrong' does not exist")]
    [InlineData("for i in s!! { }; s.Length", "SILK2015 7:10: A 'for' loop over anything but a range is not yet supported by the compiler")]
    [InlineData("do { if s != null { contine }; return } while s.Length > 1", "SILK2001 7:21: The name 'contine' does not exist in the current context")]
    public void ErrorInAnAssertion_IsReportedOnce(string statements, string error) => AssertErrorsIn(statements, error);

    /// <summary>
    /// The code after a loop without a way out never runs, which is an error. That the way out has a mistake causes no error there.
    /// </summary>
    [Theory]
    [InlineData("while true { if s != null { brek } }; s.Length")]
    [InlineData("while true { if s != null { break@a } }; s.Length")]
    [InlineData("while true { let x = s != null ? brek : 1 }; s.Length")]
    [InlineData("while true { let x = if s != null { brek } else { 1 } }; s.Length")]
    [InlineData("while !false { if s != null { brek } }; s.Length")]
    [InlineData("while c || true { if s != null { brek } }; s.Length")]
    [InlineData("do { if s != null { brek } } while true || c; s.Length")]
    [InlineData("return; while true { if s != null { brek } }; s.Length")]
    [InlineData("return; while true { if s != null { break@a } }; s.Length")]
    public void ErrorInTheOnlyWayOutOfALoop_IsTheOnlyOne(string statements)
        => Assert.Single(Analyze($"{Declarations}\n{statements} }}\nfunc Main() {{ }}").Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    /// <summary>
    /// The end of each operand is found once. Twice for each level would never finish.
    /// </summary>
    [Theory]
    [InlineData("c || (", "c")]
    [InlineData("c && (", "return")]
    [InlineData("s == null && (", "c")]
    public void NestedOperands_AreFollowedOnce(string operand, string last)
    {
        const int Depth = 60;
        var condition = string.Concat(Enumerable.Repeat(operand, Depth)) + last + new string(')', Depth);
        var (_, diagnostics, _) = Analyze($"func F(s: String?, c: Bool) {{ let x = {condition}; Print(1) }}\nfunc Main() {{ }}");
        Assert.Equal(last == "return", diagnostics.Count > 0);
    }

    [Fact]
    public void FunctionWithAFailedReturnType_MayNeverReturn()
        => AssertErrors(
            "func Fail(): Missing { while true { } }\nfunc F(s: String?): Int { if s == null { Fail() }; return s.Length }\nfunc Main() { }",
            "SILK2014 1:14: The type 'Missing' could not be found");

    /// <summary>
    /// A call that never returns proves what a <c>throw</c> in its place does. After a safe call the code still runs.
    /// </summary>
    [Theory]
    [InlineData("if s == null { Fail() }; s.Length")]
    [InlineData("let t = s ?? Fail(); t.Length; s.Length")]
    [InlineData("s != null ? 1 : Fail(); s.Length")]
    [InlineData("while true { if s == null { (Fail()) } else { break } }; s.Length")]
    [InlineData("if s == null { Environment.Exit(1) }; s.Length")]
    [InlineData("if s == null { l?.Fail() }; s.Length", "SILK2351 3:59: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first")]
    public void CallThatNeverReturns_IsAnExit(string statements, params string[] expected)
        => AssertErrors($"func Fail(): Nothing {{ while true {{ }} }}\nclass L {{ func Fail(): Nothing {{ while true {{ }} }} }}\nfunc F(s: String?, l: L?) {{ {statements} }}\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("if s == null return\n    s.Length")]
    [InlineData("if s == null or c { return }\n    s.Length; s?.Length")]
    [InlineData("if s == null { let = 1 }\n    s.Length; s?.Length")]
    [InlineData("if c { if s == null { return } } else { let = 1 }\n    s.Length")]
    public void AbandonedStatement_MayBeAnExit(string statements)
        => AssertOnlySyntaxErrors($"func F(s: String?, c: Bool) {{\n    {statements}\n}}\nfunc Main() {{ }}");

    /// <summary>
    /// Only a variable that cannot change is smart-cast, and only by a test in the condition itself.
    /// </summary>
    [Fact]
    public void OtherValues_AreNotSmartCast()
    {
        AssertErrorsIn("if (s ?? null) != null { s.Length }", MayBeNull(28, "Length", "String?"));
        AssertErrorsIn("if s?.Length != null { s.Length }", MayBeNull(26, "Length", "String?"));
        AssertErrorsIn("if v!! is Dog { v.Bark() }", "SILK2065 7:19: The type 'Any' has no member named 'Bark'");
        AssertErrorsIn("let a = (s ?? null)!!; s.Length", MayBeNull(26, "Length", "String?"));
        AssertErrorsIn("let b = v as? Dog; v.Bark()", "SILK2065 7:22: The type 'Any' has no member named 'Bark'");
        AssertErrorsIn("if named is Hidden? { named.Side }", MayBeNull(29, "Side", "Hidden?"));
        AssertErrorsIn("if named is Hidden? { named.Tag }", "SILK2084 7:29: 'Named.Tag' is a method and must be called");
        AssertErrorsIn("if (n as Any?) is Int { n + 1 }",
            "SILK2020 7:27: Operator '+' cannot be applied to operands of type 'Int?' and 'Int'\n7:25: 'Int?' may be null; use '??' in parentheses, '!!' or check for null first");
    }

    /// <summary>
    /// The code after a condition with an error counts as code that may run, even if its operands always leave.
    /// </summary>
    [Fact]
    public void BreakAfterARejectedCondition_IsAWayOut()
        => AssertErrorsBesideWarnings(
            $"{Declarations}\nif c {{ while true {{ if ((null as String?) ?? return)?.Equals(n!!) {{ break }} }} }} else {{ v!! }}; let y: Any = v }}\nfunc Main() {{ }}",
            "SILK2029 7:24: A condition must be of type 'Bool', not 'Bool?'\n7:24: 'Bool?' may be null; use '??', '!!' or copy it into a 'let' local and check the copy",
            "SILK2009 7:108: Cannot convert type 'Any?' to 'Any'\n7:108: 'Any?' may be null; use '??', '!!' or check for null first");

    /// <summary>
    /// A <c>??</c> is no test of its left value, whatever is on the right.
    /// </summary>
    [Theory]
    [InlineData("b ?? false")]
    [InlineData("b ?? (b != null)")]
    [InlineData("b ?? !(b == null)")]
    public void Coalescing_IsNoTest(string condition)
        => AssertErrors(
            $"func F(b: Bool?) {{ if {condition} {{\nlet x: Bool = b }} }}\nfunc Main() {{ }}",
            "SILK2009 2:15: Cannot convert type 'Bool?' to 'Bool'\n2:15: 'Bool?' may be null; use '??', '!!' or check for null first");

    /// <summary>
    /// Where the result of a test is not looked at, only what its operands prove holds after it.
    /// </summary>
    [Fact]
    public void UnusedTest_ProvesNothing()
    {
        AssertErrorsBesideWarnings($"{Declarations}\nif v is Plate {{ let x = v is Named; v.Tag() }} }}\nfunc Main() {{ }}",
            "SILK2315 7:39: 'Plate' implements 'Named.Tag' only for 'Named'; convert it to 'Named' first\n4:155: 'Plate.Named.Tag' is declared here");
        AssertErrorsIn("if v is Dog { let x = v is Wrong; v.Foo() }",
            "SILK2014 7:28: The type 'Wrong' could not be found", "SILK2065 7:37: The type 'Dog' has no member named 'Foo'");
        AssertErrorsIn("let x = v != null || s?.Equals(v!!); let y: Any = v",
            "SILK2029 7:22: A condition must be of type 'Bool', not 'Bool?'\n7:22: 'Bool?' may be null; use '??', '!!' or copy it into a 'let' local and check the copy",
            "SILK2009 7:51: Cannot convert type 'Any?' to 'Any'\n7:51: 'Any?' may be null; use '??', '!!' or check for null first");
    }

    [Fact]
    public void HiddenVariable_IsAnotherOne()
    {
        AssertErrorsIn("if s != null { if c { let s: String? = null; s.Length }; s.Length }", MayBeNull(48, "Length", "String?"));
        AssertErrorsIn("if s != null { let s: Int? = 1; if s != null { s + 1 }; s.HasValue }", "SILK2065 7:59: The type 'Int' has no member named 'HasValue'" + "\n7:57: compare it with 'null'");
    }

    /// <summary>
    /// A test that has an error itself, or beside it, causes no others in the branches.
    /// </summary>
    [Theory]
    [InlineData("if v is Wrong { v.X(1); v(); let a: Int = v } ", "SILK2014 7:9: The type 'Wrong' could not be found")]
    [InlineData("if v !is Wrong? { any == v; let a: Any = v } else { v.X }", "SILK2014 7:10: The type 'Wrong' could not be found")]
    [InlineData("if s is Int { s.X } else { }", "SILK2275 7:6: A value of type 'String' can never be a 'Int'")]
    [InlineData("if s != null && wrong { s.Length }", "SILK2001 7:17: The name 'wrong' does not exist in the current context")]
    [InlineData("if wrong || s == null { } else { s.Length }", "SILK2001 7:4: The name 'wrong' does not exist in the current context")]
    [InlineData("if s == wrong { s.Length }", "SILK2001 7:9: The name 'wrong' does not exist in the current context")]
    [InlineData("if s == wrong[v!!] { v.X } else { v.X }", "SILK2001 7:9: The name 'wrong' does not exist in the current context")]
    [InlineData("if v is Dog || wrong[v as Cat] { v.Bark() }", "SILK2001 7:16: The name 'wrong' does not exist in the current context")]
    [InlineData("when s { wrong -> s.Length }", "SILK2001 7:10: The name 'wrong' does not exist in the current context")]
    [InlineData("if s == 5 { s.Length }", "SILK2020 7:6: Operator '==' cannot be applied to operands of type 'String?' and 'Int'")]
    [InlineData("if s === null { } else { s.Length }", "SILK2020 7:6: Operator '===' cannot be applied to operands of type 'String?' and 'Nothing?'")]
    public void ErrorInATest_IsReportedOnce(string statement, string error) => AssertErrorsIn(statement, error);

    [Fact]
    public void TypeWithAnErrorInItsHeader_MayDeriveFromAnother()
        => AssertErrors(
            "interface Shape\nclass Odd : Missing { func Go() { } }\nfunc F(shape: Shape) { if shape is Odd { shape.Go(); shape.Unknown() } }\nfunc Main() { }",
            "SILK2014 2:13: The type 'Missing' could not be found");

    [Theory]
    [InlineData("if tile != null { tile.Grow() }", "SILK2105 7:24: Cannot call 'mutating' method 'Tile.Grow' because 'tile' is a parameter; copy it into a 'var' first")]
    [InlineData("let t = tile; if t != null { t.Side += 1 }", "SILK2087 7:32: Cannot change 'Side' because 't' is declared with 'let'; copy it into a 'var' first")]
    [InlineData("if s != null { s = \"a\" }", "SILK2023 7:16: Cannot assign to 's' because it is a parameter; copy it into a 'var' first")]
    [InlineData("if n != null { let a: String = n; n() }", "SILK2009 7:32: Cannot convert type 'Int' to 'String'\n7:32: use a template to convert it", "SILK2058 7:35: 'n' is a parameter of type 'Int' and cannot be called")]
    public void Misuse_NamesTheProvedType(string statements, params string[] errors) => AssertErrorsIn(statements, errors);

    /// <summary>
    /// A member that an object of the proved type has only for an interface is found through the declared type.
    /// </summary>
    [Fact]
    public void MemberOfTheDeclaredType_CanStillBeUsed()
    {
        AssertErrorsIn("if named is Hidden? { named?.Tag(); named!!.Tag() }");
        AssertErrorsIn("if named is Hidden { named.Tag(); named.Side; named.X }", "SILK2065 7:53: The type 'Hidden' has no member named 'X'");
        AssertErrors("""
            import System.Collections.IList
            func F(list: IList) { if list is System.Array { list[0] = "a"; list.Contains(list.Length); list.IndexOf("a") } }
            func Main() { }
            """);
    }

    [Fact]
    public void Overload_IsChosenByTheProvedType()
    {
        var program = AssertNoDiagnostics("""
            func G(a: Any?): Int = 1
            func G(a: Int): Long = 2L
            func F(a: Any?) { let x = a is Int ? G(a) : 0L; let y = a is String ? G(a) : 0; let z = a is Int || false ? G(a) : 0L }
            func Main() { }
            """);
        var statements = program.Functions.Single(static function => function.Symbol.Name == "F").Block.Statements;
        Assert.Equal(["Long", "Int", "Long"], statements.Cast<BoundVariableDeclaration>().Select(static statement => statement.Variable.Type.Name));
    }
}
