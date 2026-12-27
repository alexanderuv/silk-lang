using Silk.Compiler;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// The results of type tests with <c>is</c> and casts with <c>as</c> at run time (rules 3.15 and 3.15.1). The fixtures
/// <c>type-tests.silk</c> use them in a program.
/// </summary>
public sealed class TypeTestTests
{
    private const string Types = """
        interface Loud { func Shout(): String }
        abstract class Animal(let Name: String) { var Age: Int = 1 }
        open class Dog(name: String) : Animal(name)
        class Hound : Dog("hound"), Loud { override func Shout(): String = "HOWL" }
        class Cat : Animal("cat")
        struct Point(var X: Int) { mutating func Add(n: Int): Int { X += n; return X } }

        """;

    private static Task AssertBodyRunsAsync(string body, string expectedOutput)
        => AssertRunsAsync($"{Types}func Main() {{\n{body}\n}}", expectedOutput, WithLibrary);

    [Theory]
    // Classes, abstract classes and interfaces
    [InlineData("Hound()", "Dog", true)]
    [InlineData("Hound()", "Animal", true)]
    [InlineData("Hound()", "Loud", true)]
    [InlineData("Hound()", "Any", true)]
    [InlineData("Cat()", "Dog", false)]
    [InlineData("Cat()", "Loud", false)]
    // Structs, primitive types and String
    [InlineData("Point(1)", "Point", true)]
    [InlineData("Point(1)", "System.ValueType", true)]
    [InlineData("Point(1)", "Loud", false)]
    [InlineData("5", "Int", true)]
    [InlineData("5", "Long", false)]
    [InlineData("5", "System.IComparable", true)]
    [InlineData("5L", "Long", true)]
    [InlineData("1.5", "Double", true)]
    [InlineData("'a'", "Char", true)]
    [InlineData("true", "Bool", true)]
    [InlineData("\"a\"", "String", true)]
    [InlineData("\"a\"", "System.IDisposable", false)]
    // .NET types and nested ones
    [InlineData("Queen()", "Piece", true)]
    [InlineData("Queen()", "IRanked", true)]
    [InlineData("Pawn()", "IRanked", false)]
    [InlineData("Marker(3)", "Marker", true)]
    [InlineData("Marker(3)", "INamed", true)]
    [InlineData("Box.Label(\"a\")", "Box.Label", true)]
    // An enum is not its underlying type
    [InlineData("System.DayOfWeek.Friday", "System.DayOfWeek", true)]
    [InlineData("System.DayOfWeek.Friday", "System.Enum", true)]
    [InlineData("System.DayOfWeek.Friday", "Int", false)]
    [InlineData("5", "System.DayOfWeek", false)]
    // Null is of no type
    [InlineData("Upcasts.Missing()", "Any", false)]
    [InlineData("Upcasts.Missing()", "Dog", false)]
    [InlineData("Upcasts.Missing()", "Int", false)]
    public async Task Test_AndCast_LookAtTheObject(string value, string type, bool isOfType)
    {
        var result = isOfType ? "true" : "false";
        // The test of an Any for Any warns, and is done all the same.
        var output = await RunAsync($$"""
            {{Types}}func Main() {
                let x: Any = {{value}}
                Print("${x is {{type}}} ${!(x !is {{type}})}")
                when x { is {{type}} -> Print("matched"); else -> Print("other") }
            }
            """, options: WithLibrary);
        Assert.Equal($"{result} {result}\n{(isOfType ? "matched" : "other")}\n", output.Output);

        // 'as' succeeds exactly when 'is' is true.
        var cast = await RunAsync($"{Types}func Main() {{ let x: Any = {value}; let y = x as {type}; Print(\"cast\") }}", options: WithLibrary);
        Assert.Equal(isOfType ? "cast\n" : "", cast.Output);
        if (isOfType)
            Assert.Null(cast.Exception);
        else if (value.StartsWith("Upcasts.Missing", StringComparison.Ordinal))
            Assert.IsType<NullReferenceException>(cast.Exception);
        else
            Assert.IsType<InvalidCastException>(cast.Exception);
    }

    /// <summary>
    /// Null from .NET code that says nothing about it is of no type, also of its own static type (rule 3.15.1).
    /// </summary>
    [Theory]
    [InlineData("Upcasts.Missing() as String")]
    [InlineData("Upcasts.Missing() as Dog")]
    [InlineData("Upcasts.Missing() as Loud")]
    [InlineData("Upcasts.Missing() as Int")]
    [InlineData("Upcasts.Missing() as Double")]
    [InlineData("Upcasts.Missing() as Point")]
    [InlineData("Upcasts.Missing() as System.DayOfWeek")]
    [InlineData("Upcasts.Missing() as Any")]
    [InlineData("Upcasts.MissingPawn() as Piece")]
    [InlineData("Upcasts.MissingPawn() as Pawn")]
    public async Task CastOfNull_ThrowsNullReferenceException(string cast)
    {
        var result = await RunAsync($"{Types}func Main() {{ {cast} }}", options: WithLibrary);
        Assert.IsType<NullReferenceException>(result.Exception);
    }

    [Fact]
    public async Task FailedCast_NamesBothTypes()
    {
        var result = await RunAsync("func Main() { let x: Any = System.DayOfWeek.Friday; Print(x as Int) }");
        var exception = Assert.IsType<InvalidCastException>(result.Exception);
        Assert.Contains("System.DayOfWeek", exception.Message, StringComparison.Ordinal);
        Assert.Contains("System.Int32", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>A test whose result the type gives away still evaluates its operand, and is false for null.</summary>
    [Fact]
    public async Task TestThatAlwaysHasTheSameResult_EvaluatesItsOperand()
    {
        var result = await RunAsync("""
            func Next(): Int { Print("next"); return 1 }
            func Main() {
                Print(Next() is Int)
                Print(Next() !is Any)
                Print(Upcasts.MissingPawn() is Piece)
                Upcasts.MissingPawn() is Piece
            }
            """, options: WithLibrary);
        Assert.Equal("next\ntrue\nnext\nfalse\nfalse\n", result.Output);
        Assert.Null(result.Exception);
    }

    /// <summary>
    /// The type of a .NET value that may be null does not answer a test, so there is no warning, and null takes the way of
    /// no match (rules 3.15.1 and 3.15.2).
    /// </summary>
    [Fact]
    public async Task TestOfANetValueThatMayBeNull_FindsNull()
    {
        const string Source = """
            func Find(isFound: Bool) = isFound ? Pawn() : Upcasts.MissingPawn()
            func Describe(isFound: Bool): String = when Find(isFound) { is Piece -> "piece"; else -> "none" }
            func Main() {
                Print(Upcasts.MissingPawn() is Pawn)
                Print(Upcasts.MissingPawn() !is Pawn)
                let pawn = Upcasts.MissingPawn()
                Print("${pawn is Piece} ${Find(true) is Piece} ${Find(false) is Piece}")
                Print("${Describe(true)} ${Describe(false)}")
                when pawn { is Pawn -> Print("pawn"); !is Pawn -> Print("null") }
            }
            """;
        Assert.Empty(new Compilation(SourceText.From(Source), "program", WithLibrary).Compile(new InMemoryAssemblyOutput()));
        await AssertRunsAsync(Source, "false\ntrue\nfalse true false\npiece none\nnull\n", WithLibrary);
    }

    /// <summary>Silk cannot create an array yet, so one from a Silk assembly holds what .NET code put in it, here a null.</summary>
    [Fact]
    public async Task TestOfAnElementOfAnArrayFromASilkAssembly_FindsNull()
    {
        using var library = new SilkLibrary("Lib", """
            namespace Lib
            public class Store { public func Items() = System.Legacy.Items() }
            func Main() { }
            """, WithLibrary);
        const string Source = "func Main() { let items = Lib.Store().Items()!!; Print(\"${items[0] is String} ${items[1] is String}\") }";

        Assert.Empty(new Compilation(SourceText.From(Source), "program", library.Options).Compile(new InMemoryAssemblyOutput()));
        await AssertRunsAsync(Source, "true false\n", library.Options);
    }

    /// <summary>
    /// A cast binds tighter than <c>+</c>, a test tighter than <c>&amp;&amp;</c>, and both tighter than the ternary.
    /// </summary>
    [Theory]
    [InlineData("1 + n as Int", "3")]
    [InlineData("dog is Dog && yes", "true")]
    [InlineData("dog is Dog && !yes", "false")]
    [InlineData("dog is Cat && yes", "false")]
    [InlineData("yes && dog !is Cat", "true")]
    [InlineData("flag as Bool ? \"on\" : \"off\"", "on")]
    [InlineData("dog is Cat ? \"cat\" : \"other\"", "other")]
    public Task TestOrCast_BesideAnotherOperator_NeedsNoParentheses(string expression, string expected) => AssertBodyRunsAsync($$"""
        let n: Any = 2
        let flag: Any = true
        let yes = true
        let dog: Animal = Hound()
        Print({{expression}})
        """, $"{expected}\n");

    [Fact]
    public Task Cast_IsUsedLikeAnyValue() => AssertBodyRunsAsync("""
        let animal: Animal = Hound()
        (animal as Dog).Age = 3
        (animal as Dog).Age += 4
        (animal as Hound).Age++
        Print("${animal.Age} ${(animal as Loud).Shout()} ${(animal as Dog as Animal).Name}")
        let boxed: Any = 40
        Print(Math.Max(boxed as Int, 2) + (boxed as Int))
        let flag: Any = true
        if flag as Bool { Print("flag") }
        Print(boxed as Int == 40 ? animal as Animal === animal : false)
        """, "8 HOWL hound\n80\nflag\ntrue\n");

    /// <summary>The <c>.</c> after a type in parentheses reads a member of the result (rule 5.9.7).</summary>
    [Fact]
    public Task CastToATypeInParentheses_HasAMemberAfterIt() => AssertBodyRunsAsync("""
        let animal: Animal = Hound()
        animal as (Dog).Age = 3
        Print("${animal as (Dog).Age} ${animal as (Loud).Shout()}")
        let boxed: Any? = 40
        Print(boxed as (Int).ToString() + "!")
        let other: Any? = 40
        Print(other as? (String)?.Length ?? -1)
        """, "3 HOWL\n40!\n-1\n");

    /// <summary>
    /// The IL of a cast to an integer branches, so it is evaluated before the address of a struct that it changes is taken.
    /// </summary>
    [Fact]
    public Task CastToAnInteger_IsStoredInAStruct() => AssertBodyRunsAsync("""
        let n: Any = 5
        var point = Point(1)
        point.X = n as Int
        Print(point.X)
        point.X += n as Int
        Print(point.X)
        Print(point.Add(n as Int))
        var spot = Spot(1)
        spot.X = n as Int
        Print(spot.X)
        """, "5\n10\n15\n5\n");

    /// <summary>A struct taken out of its box, or cast to its own type, is a copy.</summary>
    [Fact]
    public Task CastOfAStruct_IsACopy() => AssertBodyRunsAsync("""
        let boxed: Any = Point(1)
        var copy = boxed as Point
        copy.X = 9
        Print("${copy.X} ${(boxed as Point).X}")
        var other = copy as Point
        other.Add(1)
        Print("${copy.X} ${other.X}")
        """, "9 1\n9 10\n");

    [Fact]
    public Task Cast_IsADefaultValueAndTheResultOfAConditional() => AssertRunsAsync($$"""
        {{Types}}func Keep(n: Long = 5 as Int, dog: Dog = Hound() as Dog): String = "$n ${dog.Name}"
        func Pick(x: Any): Any = when x {
            is Int -> x as Int + 1
            is Animal -> (x as Animal).Name
            else -> x
        }
        func Main() {
            Print(Keep())
            Print("${Pick(1)} ${Pick(Cat())} ${Pick("text")}")
        }
        """, "5 hound\n2 cat text\n");
}
