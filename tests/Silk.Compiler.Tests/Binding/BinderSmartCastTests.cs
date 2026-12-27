using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Smart casts in the branches of a conditional and in the right operand of <c>&amp;&amp;</c> and <c>||</c> (section 7.3): which
/// type a tested variable has there, and what is reported about it.
/// </summary>
public sealed class BinderSmartCastTests
{
    private const string Declarations = """
        interface Shape { func Area(): Int }; interface Named { func Tag(): Int }
        open class Animal(let Id: Int); class Dog(id: Int) : Animal(id) { func Bark() { } }; class Cat(id: Int) : Animal(id)
        struct Tile(var Side: Int) : Shape { override func Area(): Int = Side; mutating func Grow() { Side += 1 } }
        class Square(let Side: Int) : Shape { override func Area(): Int = Side }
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
    public void Conditions_Combine(string condition, string whenTrue, string whenFalse)
        => Assert.Equal((whenTrue, whenFalse), TypesAfter(condition, "s"));

    /// <summary>
    /// Several paths prove only what each of them does, and no base type that no test names (rule 7.12.1).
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
    /// The value has both types, which needs the members of both. Until then it keeps the first one, but is not null.
    /// </summary>
    [Theory]
    [InlineData("solid is Named", "solid")]
    [InlineData("shape is Named", "shape")]
    public void TestForAnUnrelatedType_ProvesOnlyThatThereIsAValue(string condition, string variable)
        => Assert.Equal("Shape", TypesAfter(condition, variable).WhenTrue);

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
        Assert.DoesNotContain(diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        IEnumerable<BoundStatement> bound = program.Functions.Single(static function => function.Symbol.Name == "F").Block.Statements;
        while (bound.Last() is BoundWhileStatement { Body: BoundBlockStatement { Statements: var inner } })
            bound = inner;
        return Assert.IsType<BoundVariableDeclaration>(bound.Last()).Variable.Type.Name;
    }

    /// <summary>
    /// A test holds after a branch if the paths on which it fails leave (rule 7.12.1).
    /// </summary>
    [Theory]
    [InlineData("if s == null { return }", "s", "String")]
    [InlineData("if s != null { } else { return }", "s", "String")]
    [InlineData("if s != null { return }", "s", "String?")]
    [InlineData("if v !is Dog { return }", "v", "Dog")]
    [InlineData("if v is Int? { return }", "v", "Any")]
    [InlineData("if s == null || s.Length == 0 { return }", "s", "String")]
    [InlineData("if s == null && c { return }", "s", "String?")]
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
    /// Code after a jump never runs, and tests in it count as they would without the jump.
    /// </summary>
    [Fact]
    public void UnreachableCode_KeepsItsSmartCasts()
        => Assert.Equal("String", TypeAfter("return\nif s == null { return }", "s"));

    /// <summary>
    /// It is not known what a branch with an error in its exit does, so a variable that it may prove something about causes no
    /// more errors.
    /// </summary>
    [Theory]
    [InlineData("if s == null { throw c }; s.Length", "SILK2005 7:16: A 'throw' expression is not yet supported by the compiler")]
    [InlineData("if s == null { break }; s.Length", "SILK2039 7:16: 'break' can only be used inside a loop")]
    [InlineData("if v !is Wrong { return }; v.X(1); v()", "SILK2014 7:10: The type 'Wrong' could not be found")]
    [InlineData("if s == null { wrong }; s.Length", "SILK2001 7:16: The name 'wrong' does not exist in the current context")]
    [InlineData("if s == null { retrun -1 }; s.Length", "SILK2001 7:16: The name 'retrun' does not exist in the current context")]
    [InlineData("if s == null { Fail() }; s.Length", "SILK2002 7:16: The function 'Fail' does not exist")]
    [InlineData("let x = if s == null { Fail(1) } else { 1 }; s.Length", "SILK2002 7:24: The function 'Fail' does not exist")]
    [InlineData("if s == null { try { return } finally { } }; s.Length", "SILK2005 7:16: A 'try' expression is not yet supported by the compiler")]
    [InlineData("try { if (s) == null || v !is Int { return } } finally { }; s.Length; v + 1", "SILK2005 7:1: A 'try' expression is not yet supported by the compiler")]
    [InlineData("s != null || return; s.Length", "SILK2016 7:14: An expression of type 'Nothing' does not produce a value")]
    [InlineData("s == null && return; s.Length", "SILK2016 7:14: An expression of type 'Nothing' does not produce a value")]
    public void ErrorInAnExit_IsReportedOnce(string statements, string error) => AssertErrorsIn(statements, error);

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
            "func Fail(): Nothing { while true { } }\nfunc F(s: String?): Int { if s == null { Fail() }; return s.Length }\nfunc Main() { }",
            "SILK2015 1:14: The 'Nothing' type in a type annotation is not yet supported by the compiler");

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
        AssertErrorsIn("if v != null && v!! is Dog { v.Bark() }", "SILK2065 7:32: The type 'Any' has no member named 'Bark'");
        AssertErrorsIn("if named is Hidden? { named.Side; named.Tag }", MayBeNull(29, "Side", "Hidden?"), MayBeNull(41, "Tag", "Hidden?"));
        AssertErrorsIn("if (n as Any?) is Int { n + 1 }",
            "SILK2020 7:27: Operator '+' cannot be applied to operands of type 'Int?' and 'Int'\n7:25: 'Int?' may be null; use '??', '!!' or check for null first");
    }

    [Fact]
    public void HiddenVariable_IsAnotherOne()
    {
        AssertErrorsIn("if s != null { if c { let s: String? = null; s.Length }; s.Length }", MayBeNull(48, "Length", "String?"));
        AssertErrorsIn("if s != null { let s: Int? = 1; if s != null { s + 1 }; s.HasValue }", MayBeNull(59, "HasValue", "Int?"));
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
    [InlineData("if s != null { s = \"a\" }", "SILK2023 7:16: Cannot assign to parameter 's'; parameters are read-only")]
    [InlineData("if n != null { let a: String = n; n() }", "SILK2009 7:32: Cannot convert type 'Int' to 'String'", "SILK2058 7:35: 'n' is a parameter of type 'Int' and cannot be called")]
    public void Misuse_NamesTheProvedType(string statements, params string[] errors) => AssertErrorsIn(statements, errors);

    /// <summary>
    /// The operators for null still take a smart-cast value.
    /// </summary>
    [Fact]
    public void OperatorForNull_TakesANarrowedValue()
        => AssertErrorsIn("if v is String && n != null { let a: Int = v?.Length ?? 0; let b: String = v ?? \"\"; let d: Bool = v != null && null == n; let e: Int = n ?? n!!; let f = v?[0] }");

    /// <summary>
    /// A member that an object of the proved type has only for an interface is found through the declared type (rule 7.12.2).
    /// </summary>
    [Fact]
    public void MemberOfTheDeclaredType_CanStillBeUsed()
    {
        AssertErrorsIn("if named is Hidden { named?.Tag(); named!!.Tag() }; if named is Hidden? { named?.Tag(); named!!.Tag() }");
        AssertErrorsIn("if named is Hidden { named.Tag(); named.Side; named.X }", "SILK2065 7:53: The type 'Hidden' has no member named 'X'");
        AssertErrors("""
            import System.Collections.IList
            func F(list: IList) { if list is System.Array { list[0] = "a"; list.Contains(list.Length); list.IndexOf("a"); list?.Clear() } }
            func Main() { }
            """);
    }

    [Fact]
    public void Overload_IsChosenByTheProvedType()
    {
        var program = AssertNoDiagnostics("""
            func G(a: Any?): Int = 1
            func G(a: Int): Long = 2L
            func F(a: Any?) { let x = a is Int ? G(a) : 0L; let y = a is String ? G(a) : 0 }
            func Main() { }
            """);
        var statements = program.Functions.Single(static function => function.Symbol.Name == "F").Block.Statements;
        Assert.Equal(["Long", "Int"], statements.Cast<BoundVariableDeclaration>().Select(static statement => statement.Variable.Type.Name));
    }
}
