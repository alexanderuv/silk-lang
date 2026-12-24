using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Type tests with <c>is</c> and <c>!is</c>, also in <c>when</c>, and casts with <c>as</c> (rules 3.15 to 3.15.3).
/// </summary>
public sealed class BinderTypeTestTests
{
    // Main is the second line, and what it declares after the parameters of F starts on the third.
    private const string Types = """
        interface Shape { func Area(): Double }; interface Loud { }; open class Animal(var Name: String) { func Hi(): Int = 1; private let Secret: Int = 1 }; open class Dog : Animal("") { class Tag }; class Cat : Animal("") { }; class Tin : Shape { override func Area(): Double = 1.0 }; struct Point(var X: Int); class Outer { class Inner }
        func Main() { }; func F(x: Any, animal: Animal, dog: Dog, cat: Cat, tin: Tin, shape: Shape, point: Point, day: System.DayOfWeek, stream: System.IO.Stream) {

        """;

    private static string InF(string statement) => $"{Types}{statement}\n}}";

    /// <summary>
    /// Gets the diagnostics of <paramref name="statement"/>, each with its severity and column.
    /// </summary>
    private static IEnumerable<string> Diagnose(string statement)
    {
        var (_, diagnostics, text) = Analyze(InF(statement));
        return diagnostics.Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return $"{diagnostic.Severity} {diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}";
        });
    }

    [Theory]
    [InlineData("x is Dog")]
    [InlineData("x !is Animal")]
    [InlineData("x is Shape")]
    [InlineData("x is Point")]
    [InlineData("x is Int")]
    [InlineData("x is String")]
    [InlineData("x is System.IO.Stream")]
    [InlineData("x is System.IComparable")]
    [InlineData("x is System.DayOfWeek")]
    [InlineData("x is Outer.Inner")]
    [InlineData("animal is Dog")]
    [InlineData("shape is Tin")]
    [InlineData("shape is Loud")]
    // A subclass may implement the interface.
    [InlineData("animal is Shape")]
    [InlineData("shape is Animal")]
    [InlineData("stream is Shape")]
    [InlineData("shape is System.IO.Stream")]
    [InlineData("dog is System.IDisposable")]
    [InlineData("stream is System.IO.MemoryStream")]
    public void Test_ThatMaySucceedOrFail_ReportsNothingElse(string test)
        => Assert.Empty(Diagnose(test));

    [Theory]
    // Two classes of which neither extends the other
    [InlineData("dog is Cat", "3:5", "Dog", "Cat")]
    [InlineData("animal is Dog.Tag == false", "3:8", "Animal", "Tag")]
    [InlineData("dog !is Cat", "3:5", "Dog", "Cat")]
    [InlineData("dog as Cat", "3:5", "Dog", "Cat")]
    [InlineData("stream is System.Version", "3:8", "Stream", "Version")]
    [InlineData("stream is Dog", "3:8", "Stream", "Dog")]
    [InlineData("\"a\" is Dog", "3:5", "String", "Dog")]
    // An interface and a type that cannot be extended
    [InlineData("cat is Shape", "3:5", "Cat", "Shape")]
    [InlineData("shape as Cat", "3:7", "Shape", "Cat")]
    [InlineData("point is Shape", "3:7", "Point", "Shape")]
    [InlineData("shape is Point", "3:7", "Shape", "Point")]
    [InlineData("\"a\" is System.IDisposable", "3:5", "String", "IDisposable")]
    [InlineData("shape is String", "3:7", "Shape", "String")]
    [InlineData("5 is System.IDisposable", "3:3", "Int", "IDisposable")]
    [InlineData("\"a\".ToCharArray() is System.IDisposable", "3:19", "Array<Char>", "IDisposable")]
    // A value type and another type
    [InlineData("\"a\" is Int", "3:5", "String", "Int")]
    [InlineData("5L is Int", "3:4", "Long", "Int")]
    [InlineData("5 !is Long", "3:3", "Int", "Long")]
    [InlineData("'a' as Int", "3:5", "Char", "Int")]
    [InlineData("day is Int", "3:5", "DayOfWeek", "Int")]
    [InlineData("5 as System.DayOfWeek", "3:3", "Int", "DayOfWeek")]
    [InlineData("point is Dog", "3:7", "Point", "Dog")]
    public void Test_ThatCanNeverSucceed_IsAnError(string test, string position, string from, string to)
        => Assert.Equal([$"Error SILK2275 {position}: A value of type '{from}' can never be a '{to}'"], Diagnose(test));

    [Theory]
    [InlineData("dog is Animal", "3:5", "true")]
    [InlineData("dog is Dog", "3:5", "true")]
    [InlineData("dog !is Animal", "3:5", "false")]
    [InlineData("5 is Int", "3:3", "true")]
    [InlineData("5 is Any", "3:3", "true")]
    [InlineData("5 is System.IComparable", "3:3", "true")]
    [InlineData("tin !is Shape", "3:5", "false")]
    [InlineData("day is System.Enum", "3:5", "true")]
    [InlineData("point is System.ValueType", "3:7", "true")]
    [InlineData("x is Any", "3:3", "true")]
    public void Test_ThatTheTypeAnswers_IsAWarning(string test, string position, string result)
        => Assert.Equal([$"Warning SILK2276 {position}: The result of this test is always '{result}'"], Diagnose(test));

    [Fact]
    public void Test_ThatIsAlwaysTrue_IsNoConstantForFlowAnalysis()
    {
        Assert.Equal(
            ["Warning SILK2276 1:31: The result of this test is always 'true'", "Error SILK2010 1:6: Function 'F' must return a value of type 'Int'"],
            FormatAll("func F(s: String): Int { if s is String { return 1 } }\nfunc Main() { }"));
        Assert.Equal(
            ["Warning SILK2276 1:34: The result of this test is always 'true'", "Error SILK2010 1:6: Function 'F' must return a value of type 'Int'"],
            FormatAll("func F(s: String): Int { while s is String { } }\nfunc Main() { }"));

        static IEnumerable<string> FormatAll(string source)
        {
            var (_, diagnostics, text) = Analyze(source);
            return diagnostics.Select(diagnostic => $"{diagnostic.Severity} {diagnostic.Descriptor.Id} {Position(diagnostic)}: {diagnostic.Message}");

            string Position(Diagnostic diagnostic)
            {
                var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
                return $"{line}:{column}";
            }
        }
    }

    [Theory]
    [InlineData("x is Unit", "3:6", "Unit", "is")]
    [InlineData("x !is Unit", "3:7", "Unit", "!is")]
    [InlineData("x is System.Void", "3:6", "Unit", "is")]
    [InlineData("x as Nothing", "3:6", "Nothing", "as")]
    [InlineData("x is Nothing", "3:6", "Nothing", "is")]
    [InlineData("x is System.Math", "3:6", "Math", "is")]
    [InlineData("when x { !is Unit -> 1 }", "3:14", "Unit", "!is")]
    public void TypeWithoutValues_IsAnError(string test, string position, string type, string @operator)
        => Assert.Equal([$"Error SILK2278 {position}: '{type}' cannot follow '{@operator}' because it has no values to test for"], Diagnose(test));

    [Theory]
    [InlineData("5L as Int", "3:4", "ToInt", "Long", "Int")]
    [InlineData("5 as Long", "3:3", "ToLong", "Int", "Long")]
    [InlineData("5 as Int8", "3:3", "ToInt8", "Int", "Int8")]
    [InlineData("1.5 as Float", "3:5", "ToFloat", "Double", "Float")]
    [InlineData("point.X as Double", "3:9", "ToDouble", "Int", "Double")]
    public void CastBetweenNumbers_NamesTheConversion(string cast, string position, string function, string from, string to)
        => Assert.Equal([$"Error SILK2277 {position}: 'as' does not convert numbers; use '{function}()' to convert '{from}' to '{to}'"], Diagnose(cast));

    [Theory]
    [InlineData("let a: Dog = animal as Dog")]
    [InlineData("let a: Animal = dog as Animal")]
    [InlineData("let a: Dog = dog as Dog")]
    [InlineData("let a: Shape = tin as Shape")]
    [InlineData("let a: Point = x as Point")]
    [InlineData("let a: Any = 5 as Any")]
    [InlineData("let a: System.IComparable = 5 as System.IComparable")]
    [InlineData("let a: Int = 5 as Int")]
    [InlineData("let a: Long = 5 as Int")]
    [InlineData("(animal as Dog).Name = \"b\"")]
    [InlineData("(animal as Dog).Name += \"b\"")]
    [InlineData("animal as Dog")]
    public void Cast_HasTheTypeAfterAs(string statement)
        => Assert.Empty(Diagnose(statement));

    /// <summary>The value is of the type after <c>as</c>, and no literal that could adapt to another one.</summary>
    [Fact]
    public void CastOfALiteral_IsNoLiteral()
        => Assert.Equal(
            ["Error SILK2026 3:15: Cannot implicitly convert type 'Int' to 'Int8' because the conversion could lose data; use 'ToInt8()' to convert it"],
            Diagnose("let a: Int8 = 5 as Int"));

    [Fact]
    public void CastOfAStruct_IsACopyThatCannotChange()
    {
        const string Message = "Cannot change 'X' because it belongs to a temporary copy";
        Assert.Equal([$"Error SILK2087 3:14: {Message}"], Diagnose("(x as Point).X = 3"));
        Assert.Equal([$"Error SILK2087 3:29: {Message}"], Diagnose("var p = point; (p as Point).X = 3"));
    }

    [Theory]
    [InlineData("animal as Dog.Name", "3:15", "Dog", "Name")]
    [InlineData("animal as Dog.Name.Length", "3:15", "Dog", "Name")]
    [InlineData("animal as Dog.Hi()", "3:15", "Dog", "Hi")]
    [InlineData("x as String.Length", "3:13", "String", "Length")]
    [InlineData("x as System.IO.Stream.Length", "3:23", "System.IO.Stream", "Length")]
    [InlineData("x as Int.ToLong()", "3:10", "Int", "ToLong")]
    [InlineData("animal as Dog.ToString()", "3:15", "Dog", "ToString")]
    [InlineData("shape as Shape.ToString()", "3:16", "Shape", "ToString")]
    [InlineData("x as Point.X", "3:12", "Point", "X")]
    // One overload is static, another is not.
    [InlineData("x as String.Equals", "3:13", "String", "Equals")]
    public void MemberAfterTheTypeOfACast_SuggestsParentheses(string cast, string position, string type, string member)
        => Assert.Equal(
            [$"Error SILK2279 {position}: '{type}' has no nested type '{member}'; use '(... as {type}).{member}' to read the member"],
            Diagnose(cast));

    /// <summary>A private member of the same name, an overload or one of the base class, is not the one that is meant.</summary>
    [Theory]
    [InlineData("Base.Over")]
    [InlineData("Derived.Hi")]
    [InlineData("Derived.Size")]
    public void MemberAfterTheTypeOfACast_BesideAPrivateOne_SuggestsParentheses(string member)
    {
        var (_, diagnostics, text) = Analyze($$"""
            open class Base() {
                func Over(x: Int): Int = x
                private func Over(s: String): Int = 0
                private func Hi(): Int = 1
                private let Size: Int = 1
            }
            class Derived : Base() {
                func Hi(): Int = 2
                let Size: Int = 5
            }
            func F(b: Base) {
                b as {{member}}
            }
            func Main() { }
            """);

        var error = Assert.Single(diagnostics);
        Assert.Equal("SILK2279", error.Descriptor.Id);
        Assert.Equal((12, 10 + member.IndexOf('.') + 1), text.GetLineAndColumn(error.Span.Start));
    }

    [Theory]
    [InlineData("animal as Dog.Nope", "Error SILK2014 3:11: The type 'Dog.Nope' could not be found")]
    // A static member is none of the result.
    [InlineData("x as String.Empty", "Error SILK2014 3:6: The type 'String.Empty' could not be found")]
    [InlineData("x as Int.MaxValue", "Error SILK2014 3:6: The type 'Int.MaxValue' could not be found")]
    [InlineData("animal as Dog.ReferenceEquals", "Error SILK2014 3:11: The type 'Dog.ReferenceEquals' could not be found")]
    [InlineData("shape as Shape.ReferenceEquals", "Error SILK2014 3:10: The type 'Shape.ReferenceEquals' could not be found")]
    [InlineData("x as Point.ReferenceEquals", "Error SILK2014 3:6: The type 'Point.ReferenceEquals' could not be found")]
    [InlineData("x as String.Join", "Error SILK2014 3:6: The type 'String.Join' could not be found")]
    [InlineData("x as System.DayOfWeek.Friday", "Error SILK2014 3:6: The type 'System.DayOfWeek.Friday' could not be found")]
    [InlineData("x as System.Math.PI", "Error SILK2014 3:6: The type 'System.Math.PI' could not be found")]
    [InlineData("x as System.Math.ToString", "Error SILK2014 3:6: The type 'System.Math.ToString' could not be found")]
    [InlineData("x as Unit.ToString", "Error SILK2014 3:6: The type 'Unit.ToString' could not be found")]
    [InlineData("x as System.MemoryExtensions.SpanSplitEnumerator", "Error SILK2015 3:6: A generic type is not yet supported by the compiler")]
    [InlineData("animal is Dog.Name", "Error SILK2014 3:11: The type 'Dog.Name' could not be found")]
    [InlineData("animal as Animal.Secret", "Error SILK2066 3:18: 'Secret' is private and cannot be used here")]
    [InlineData("x as Nope", "Error SILK2014 3:6: The type 'Nope' could not be found")]
    [InlineData("nope is Dog", "Error SILK2001 3:1: The name 'nope' does not exist in the current context")]
    [InlineData("Main() is Dog", "Error SILK2016 3:1: An expression of type 'Unit' does not produce a value")]
    [InlineData("x as? Dog", "Error SILK2005 3:1: An 'as?' cast is not yet supported by the compiler")]
    [InlineData("x as Dog?", "Error SILK2015 3:6: A nullable type is not yet supported by the compiler")]
    [InlineData("x is Dog?", "Error SILK2015 3:6: A nullable type is not yet supported by the compiler")]
    [InlineData("x is System.Collections.Generic.List<Int>", "Error SILK2015 3:6: A generic type is not yet supported by the compiler")]
    [InlineData("x is (Int) -> Int", "Error SILK2015 3:6: A function type is not yet supported by the compiler")]
    public void OtherErrorInATestOrCast_IsReportedOnce(string test, string expected)
        => Assert.Equal([expected], Diagnose(test));

    /// <summary>A class whose supertypes are not known because of an error may be of any type.</summary>
    [Theory]
    [InlineData("bad is Shape")]
    [InlineData("bad as Shape")]
    [InlineData("shape is Bad")]
    [InlineData("bad is Animal")]
    [InlineData("animal as Bad")]
    [InlineData("when bad { is Shape -> 1; is Animal -> 2 }")]
    public void ClassWithAnUnknownBaseType_ReportsNothingMore(string test)
        => AssertErrors(
            $"interface Shape {{ }}; open class Animal; class Bad : Missing\nfunc Main() {{ }}; func F(bad: Bad, shape: Shape, animal: Animal) {{ {test} }}",
            "SILK2014 1:53: The type 'Missing' could not be found");

    [Theory]
    [InlineData("when animal { is Dog -> 1; is Dog -> 2 }", "3:28: 'is Dog'")]
    [InlineData("when animal { is Dog, is Dog -> 1 }", "3:23: 'is Dog'")]
    [InlineData("when x { is Animal -> 1; is Cat, is Point -> 2 }", "3:26: 'is Cat'")]
    [InlineData("when x { is Shape -> 1; is Tin -> 2 }", "3:25: 'is Tin'")]
    [InlineData("when x { is System.IComparable -> 1; 5 -> 2; is Int -> 3 }", "3:46: 'is Int'")]
    public void Condition_WhoseTypeAnEarlierOneCovers_IsAWarning(string when, string expected)
        => Assert.Equal([$"Warning SILK2046 {expected} is already covered by an earlier 'when' entry"], Diagnose(when));

    [Theory]
    [InlineData("when x { is Dog -> 1; is Animal -> 2; is Cat -> 3 }", "Warning SILK2046 3:39: 'is Cat' is already covered by an earlier 'when' entry")]
    [InlineData("when x { is Dog -> 1; is Animal -> 2 }")]
    [InlineData("when x { !is Dog -> 1; is Dog -> 2 }")]
    [InlineData("when x { is Dog, is Cat -> 1; 5, \"a\" -> 2; !is Int -> 3; else -> 4 }")]
    [InlineData("when dog { is Animal -> 1; is Cat -> 2 }",
        "Warning SILK2276 3:12: The result of this test is always 'true'", "Error SILK2275 3:28: A value of type 'Dog' can never be a 'Cat'")]
    [InlineData("when animal { is Animal -> 1; is Dog -> 2 }",
        "Warning SILK2276 3:15: The result of this test is always 'true'", "Warning SILK2046 3:31: 'is Dog' is already covered by an earlier 'when' entry")]
    [InlineData("when { is Dog -> 1 }", "Error SILK2044 3:8: An 'is' condition needs a 'when' subject to test")]
    [InlineData("let a = when animal { is Animal -> 1 }",
        "Warning SILK2276 3:23: The result of this test is always 'true'",
        "Error SILK2042 3:9: 'when' must have an 'else' branch when its value is used, unless its entries cover every value")]
    public void Conditions_AreTestedLikeExpressions(string when, params string[] expected)
        => Assert.Equal(expected, Diagnose(when));

    [Fact]
    public void Test_IsOfTheObject()
    {
        var test = Assert.IsType<BoundTypeTestExpression>(BindLastInitializer("let a: Any = 1\nlet b = a is Int"));
        Assert.Equal((TypeSymbol.Int, TypeSymbol.Bool), (test.TestedType, test.Type));
        Assert.IsType<BoundVariableExpression>(test.Operand);
    }
}
