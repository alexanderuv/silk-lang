using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// A smart-cast value has all the types that tests have proved for it, and the one it is declared with.
/// </summary>
public sealed class BinderSmartCastTypesTests
{
    private const string Declarations = """
        interface Named { let Name: String; func Tag(): Int; func Size(): Int }
        interface Loud { let Name: Int; func Tag(): Int; func Size(n: Int): Int; let Shape: Int }
        open class Shape { let Name: Bool = true; var Side: Int = 1; func Area(): Int = 1 }
        class Circle : Shape(); class Square : Shape(), Named { override let Named.Name: String = ""; override func Named.Tag(): Int = 1; override func Named.Size(): Int = 1; func Tag(n: Int): Int = n }
        open class Animal; class Dog : Animal(), Named { override let Name: String = ""; override func Tag(): Int = 1; override func Size(): Int = 1 }; class Cat : Animal(); struct Tile(var Side: Int, override let Name: String) : Named { override func Named.Tag(): Int = 1; override func Size(): Int = 1; mutating func Grow() { Side += 1 } }
        func OfShape(shape: Shape): Int = 1; func OfNamed(named: Named): Int = 1; func Pick(a: Shape): String = ""; func Pick(a: Named): Int = 1; func Pick(a: Loud): Bool = true; func One(a: Any): String = ""; func One(a: Named): Int = 1; func Two(a: Shape, b: Any): Int = 1; func Two(a: Any, b: Named): Int = 2; func Near(a: Shape?): String = ""; func Near(a: Any): Int = 1; func Rank(a: Shape?): String = ""; func Rank(a: Named): Int = 1; func Pair(a: Shape?, b: Dog?): String = ""; func Pair(a: Any, b: Dog?): Int = 1; func Pair(a: Any, b: Animal): Bool = true
        func F(c: Bool, v: Any?, shape: Shape, animal: Animal, cat: Cat, circle: Circle, square: Square, named: Named, tile: Tile?) {
        """;

    private const string All = "if v !is Shape || v !is Named || v !is Loud { return }; ";

    /// <summary>
    /// Asserts the errors of <paramref name="statements"/>, which start line 8.
    /// </summary>
    private static void AssertErrorsIn(string statements, params string[] expected)
        => AssertErrors($"{Declarations}\n{statements} }}\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("v.Area() + v.Side + v.Size() + v.Size(2) + v.Tag()")]
    [InlineData("let a: Int = v.Name; v as Named; let b: Int = v.Name; let d: Bool = Pick(v)")]
    [InlineData("if c { v as Shape }; while c { v as Named; break }; let a: Int = v.Name")]
    [InlineData("OfShape(v) + OfNamed(v); let s: Shape = v; let n: Named? = v; let x: Bool = Pick(v)")]
    [InlineData("let x: Bool = Pick(c ? v : v); let y: Bool = Pick(when { c -> v; else -> { v } })")]
    [InlineData("v == shape; shape != v; v === shape; v == circle; v == named; named === v")]
    [InlineData("when v { shape -> 1; named -> 2; else -> 3 }; when v { is Circle -> 1; else -> 2 }", "SILK2275 8:112: A value of type 'Loud' can never be a 'Circle'")]
    [InlineData("v.Side = 2; v.Side += 1")]
    [InlineData("let a: Shape = c ? v : circle; let b = c ? v : circle; b.Side; let d = c ? named : v; d.Tag()")]
    [InlineData("v is Square", "SILK2275 8:59: A value of type 'Loud' can never be a 'Square'")]
    [InlineData("let l = v; l.Area()", "SILK2065 8:70: The type 'Loud' has no member named 'Area'")]
    [InlineData("v.Nope", "SILK2065 8:59: The type 'Loud' has no member named 'Nope'")]
    [InlineData("v == 5", "SILK2020 8:59: Operator '==' cannot be applied to operands of type 'Loud' and 'Int'")]
    [InlineData("let x: Cat = v", "SILK2009 8:70: Cannot convert type 'Loud' to 'Cat'")]
    public void ValueWithSeveralTypes_IsUsedAsEachOfThem(string statements, params string[] errors)
        => AssertErrorsIn(All + statements, errors);

    /// <summary>
    /// A value that may still be null has the types too, and so has the one that a safe call or a <c>??</c> uses.
    /// </summary>
    [Theory]
    [InlineData("if v is Shape? && v is Named? { v?.Area(); v?.Size(); v?.Side = 2; v!!.Side; v.Area() }")]
    [InlineData("if v is Shape? && v is Named? { let s: Shape = v ?? circle; let n: Named = v ?? named; let x = v ?? circle; x.Side }")]
    [InlineData("if named is Square { named.Tag() + named.Tag(1) }; if shape is Named { shape.Side + shape.Size() }")]
    [InlineData("if tile is Named { tile.Size() + tile.Side }")]
    [InlineData("if v is Loud && v is Named { let b: String = v.Name; let x: Int = Pick(v) }; if v is Named && v is Shape { let d: Bool = v.Name; let y: String = Pick(v) }")]
    [InlineData("if v is Named? && v is Shape? { let e: String = Pick(v ?? circle); let d: String = Pick(v!!) }")]
    [InlineData("shape as Named; let d: Bool = shape.Name; let y: String = Pick(shape); shape.Tag(); let n: Named = shape; let s = shape; s.Area()")]
    [InlineData("let a: String = One(shape); shape as Named; let b: Int = One(shape); Two(circle, circle)")]
    [InlineData("v as Named; v as Shape; let b: String = v.Name; let x: Int = Pick(v); v.Area()")]
    [InlineData("if shape is Named { if c { v as Shape } else { v as Named }; let x: Int = Pick(shape) }")]
    [InlineData("if v is Tile? { when v { null -> 0; else -> v.Side } }; if v is Shape? && v is Named? { when v!! { circle -> 1; named -> 2; else -> v.Area() + v.Size() } }")]
    [InlineData("when named { is Shape -> named.Area() + named.Tag(); !is Loud -> named.Size(); else -> named.Size() + named.Size(1) }")]
    public void NullableValueWithSeveralTypes_IsUsedAsEachOfThem(string statements) => AssertErrorsIn(statements);

    /// <summary>
    /// A type that the declared type has anyway is not proved, so a member that is implemented only for an interface still needs a cast.
    /// </summary>
    [Theory]
    [InlineData("File", "(x as Log).Write(); ")]
    [InlineData("File", "x as Log?; ")]
    [InlineData("File", "if x is Log { ", " }")]
    [InlineData("File", "when x { is Log -> ", "; else -> { } }")]
    [InlineData("File?", "x as Log; ")]
    [InlineData("File?", "if x is Log { ", " }")]
    public void TypeThatAValueHasAnyway_IsNotProved(string type, string before, string after = "")
        => AssertErrorsBesideWarnings(
            $$"""
            interface Log { func Write() }
            class File : Log { override func Log.Write() { } }
            func Use(x: {{type}}) {
            {{before}}x.Write(){{after}} }
            func Main() { }
            """,
            $"SILK2315 4:{before.Length + 3}: 'File' implements 'Log.Write' only for 'Log'; convert it to 'Log' first\n2:38: 'File.Log.Write' is declared here");

    /// <summary>
    /// The first of its types chooses before a nullable type is compared with a supertype, so <c>Any</c>, which takes that one,
    /// is chosen when the nullable type takes only a later one.
    /// </summary>
    [Theory]
    [InlineData("v as Shape; let s: String = Near(v)")]
    [InlineData("v as Named; v as Shape; let n: Int = Near(v)")]
    [InlineData("v as Circle; let s: String = Near(v); let t: String = Near(c ? v : circle); let u: Int = Near(c ? v : cat)")]
    [InlineData("v as Square; let s: String = Near(v)")]
    [InlineData("if v is Shape && v is Named { let n: Int = Near(v); let r: Int = Rank(v) }; if v is Named && v is Shape { let n: String = Near(v); let r: String = Rank(v) }")]
    [InlineData("if v is Shape && v is Named { let n: Int = Pair(v, Dog()) }; if v is Named && v is Shape { let n: String = Pair(v, Dog()) }")]
    public void OverloadWithANullableType_IsComparedByTheTypesOfTheValue(string statements) => AssertErrorsIn(statements);

    /// <summary>
    /// The type that converts to the other and the first type of the value choose different overloads, so of three with one
    /// parameter, none is more specific than both others.
    /// </summary>
    [Theory]
    [InlineData("Star", "x is Animal", "F(x: Pet); F(x: Named?); F(x: Any)", 2)]
    [InlineData("Animal", "x is Pet && x is Named", "F(x: Animal); F(x: Pet?); F(x: Any)", 3)]
    public void OverloadsOfWhichNoneIsTheClosest_AreAmbiguous(string declared, string test, string overloads, int count)
    {
        var functions = overloads.Split("; ");
        AssertErrors(
            $$"""
            func Use(x: {{declared}}) { if {{test}} { F(x) } }
            {{string.Join('\n', functions.Select(static function => $"func {function} {{ }}"))}}
            func Main() { }
            interface Pet
            interface Named
            interface Star : Pet, Named
            open class Animal
            class Lion : Animal(), Star
            """,
            string.Join('\n',
            [
                $"SILK2056 1:{"func Use(x: ) { if  { ".Length + declared.Length + test.Length + 1}: The call to 'F' is ambiguous between {count} overloads",
                .. functions.Take(count).Select(static (function, i) => $"{i + 2}:6: Candidate: {function}"),
            ]));
    }

    /// <summary>
    /// Where the branches have no common type, those that a smart-cast one has besides count, most derived first.
    /// </summary>
    [Theory]
    [InlineData("let b = animal is Dog ? animal : Cat()", "Animal")]
    [InlineData("let b = animal is Dog ? animal : Dog()", "Dog")]
    [InlineData("let b = if animal is Dog { animal } else { Cat() }", "Animal")]
    [InlineData("let b = when { animal is Dog -> animal; else -> Cat() }", "Animal")]
    [InlineData("let b = animal is Dog ? (c ? animal : Dog()) : Cat()", "Animal")]
    [InlineData("let b = animal is Dog ? (c ? animal : null) : Cat()", "Animal?")]
    [InlineData("v as Animal?; v as Dog?; let b = v ?? Cat()", "Animal")]
    [InlineData("v as Animal; v as Dog; let b = c ? v : Cat()", "Animal")]
    [InlineData("v as Dog; let b = c ? v : Cat()", "Any")]
    [InlineData("v as Shape; v as Named; let b = c ? v : circle", "Shape")]
    [InlineData("if named !is Loud || v !is Loud || v !is Named { return }; let b = c ? named : v", "Loud")]
    public void Conditional_HasAnotherTypeOfASmartCastBranch(string statements, string type)
        => AssertErrorsIn($"{statements}; let z: Cat = b",
            $"SILK2009 8:{statements.Length + 16}: Cannot convert type '{type}' to 'Cat'{(type == "Any" ? $"\n8:{statements.Length + 16}: use 'as Cat' to convert it" : "")}");

    [Theory]
    [InlineData("if animal is Dog { animal == cat }", "SILK2020 8:27: Operator '==' cannot be applied to operands of type 'Dog' and 'Cat'")]
    [InlineData("let b = animal is Dog ? animal : 5", "SILK2034 8:23: The branches of '? :' have incompatible types 'Dog' and 'Int'")]
    [InlineData("v as Shape; v as Named; let b = c ? v : c ? shape : cat", "SILK2034 8:43: The branches of '? :' have incompatible types 'Shape' and 'Cat'")]
    [InlineData("if named is Square { named.Tag(\"\") }", "SILK2007 8:32: Argument for parameter 'n' of 'Square.Tag': cannot convert type 'String' to 'Int'")]
    [InlineData("Two(circle, shape); shape as Named; Two(circle, shape)", "SILK2056 8:37: The call to 'Two' is ambiguous between 2 overloads\n6:237: Candidate: Two(a: Shape, b: Any)\n6:274: Candidate: Two(a: Any, b: Named)")]
    [InlineData("if tile is Named { tile.Grow() }", "SILK2105 8:25: Cannot call 'mutating' method 'Tile.Grow' because 'tile' is a parameter; copy it into a 'var' first")]
    [InlineData("if v is Tile? { v?.Grow() }", "SILK2360 8:17: Cannot change 'v' in place because its type 'Tile?' is nullable; copy its value to a 'var' with '!!' or after a null check, and change the copy")]
    public void UseThatNoTypeAllows_IsReportedForTheTypeOfTheValue(string statements, string error) => AssertErrorsIn(statements, error);

    /// <summary>
    /// A tested type with a supertype that is not known may have any member, so only that is reported.
    /// </summary>
    [Theory]
    [InlineData("v is Named && v is Broken", "interface Broken : Nope { }", 20)]
    [InlineData("v is Broken && v is Named", "interface Broken : Nope { }", 20)]
    [InlineData("v is Named && v is Broken", "open class Broken : Nope { private func Tag(): Int = 1 }", 21)]
    public void MemberThatATypeMayInheritFromAnUnknownOne_IsNoSecondError(string condition, string broken, int column) => AssertErrors(
        $"{broken}; interface Named {{ func Tag(): Int }}\nfunc F(v: Any) {{ if {condition} {{ v.Tag(\"s\"); v.Nope; v.Nope() }} }}\nfunc Main() {{ }}",
        $"SILK2014 1:{column}: The type 'Nope' could not be found");

    /// <summary>
    /// A subtype is proved also for a value whose declared type has a supertype that is not known.
    /// </summary>
    [Fact]
    public void SubtypeOfATypeWithAnUnknownSupertype_IsProved() => AssertErrors(
        "open class Broken : Nope; class Known : Broken() { func Only(): Int = 1 }\nfunc F(x: Broken) { if x is Known { let s: String = x.Only() } }\nfunc Main() { }",
        "SILK2014 1:21: The type 'Nope' could not be found",
        "SILK2009 2:53: Cannot convert type 'Int' to 'String'\n2:53: use a template to convert it");

    /// <summary>
    /// The value has its other types also where a test names the one it is declared with again, which is only a warning.
    /// </summary>
    [Fact]
    public void DeclaredTypeTestedAgain_KeepsTheOthers()
    {
        var (_, diagnostics, _) = Analyze($"{Declarations}\nif named is Loud {{ if named is Named {{ named.Size(); named.Size(1) }} }} }}\nfunc Main() {{ }}");
        Assert.DoesNotContain(diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }
}
