using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Text;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Type tests with <c>is</c> and <c>!is</c>, also in <c>when</c>, and casts with <c>as</c> and <c>as?</c>.
/// </summary>
public sealed class BinderTypeTestTests
{
    private static readonly CoreTypes LibraryCore = TestReferences.LoadCore(TestReferences.WithLibrary);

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
        return Format(diagnostics, text);
    }

    /// <summary>
    /// Gets the binder's diagnostics of <paramref name="statement"/>, which uses the test library and is on the third line.
    /// </summary>
    private static IEnumerable<string> DiagnoseWithLibrary(string statement)
    {
        var (program, text) = Bind($$"""
            func Find() = Upcasts.MissingPawn(); func FindAgain() = Find(); func Declared(): Pawn = Upcasts.MissingPawn()!!; let Found = Find(); class Holder { let Held = Upcasts.MissingPawn() }
            func Main() { }; func F(flag: Bool, pawn: Pawn, piece: Piece, legacy: Legacy) {
            {{statement}}
            }
            """, LibraryCore);
        return Format(program.Diagnostics, text);
    }

    private static IEnumerable<string> Format(IEnumerable<Diagnostic> diagnostics, SourceText text)
        => diagnostics.Select(diagnostic =>
        {
            var (line, column) = text.GetLineAndColumn(diagnostic.Span.Start);
            return $"{diagnostic.Severity} {diagnostic.Descriptor.Id} {line}:{column}: {diagnostic.Message}";
        });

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
    [InlineData("n is Long", "use 'ToLong()'")]
    [InlineData("o is Long", "use '?.ToLong()'")]
    [InlineData("n * n is Long", "put it in parentheses and use 'ToLong()'")]
    public void TestOfANumberForAnotherOne_IsToldToConvert(string test, string advice)
        => AssertErrors(
            $"func F(n: Int, o: Int?) {{\n{test} }}\nfunc Main() {{ }}",
            $"SILK2275 2:{test.IndexOf("is", StringComparison.Ordinal) + 1}: A value of type 'Int' can never be a 'Long'\n2:1: {advice} to convert it instead of testing it");

    [Fact]
    public void CastOfANegatedNumber_IsToldToConvertItInParentheses()
        => AssertErrors(
            "func F(n: Int) {\n-n as Long }\nfunc Main() { }",
            "SILK2277 2:4: 'as' does not convert numbers; put it in parentheses and use 'ToLong()' to convert 'Int' to 'Long'");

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

    /// <summary>
    /// A .NET value may be null if its member says nothing about that, and null is of no type.
    /// </summary>
    [Theory]
    [InlineData("Upcasts.MissingPawn() is Pawn")]
    [InlineData("Upcasts.MissingPawn() is Piece")]
    [InlineData("Upcasts.MissingPawn() is Any")]
    [InlineData("Upcasts.MissingPawn() !is INamed")]
    [InlineData("(Upcasts.MissingPawn()) is Piece")]
    [InlineData("legacy.Field is String")]
    [InlineData("legacy.Next is Legacy")]
    [InlineData("legacy[0] is String")]
    [InlineData("Legacy.Blank is String")]
    [InlineData("Legacy.Items()!![0] is String")]
    [InlineData("Legacy.Rows()!![1] is Any")]
    // A conditional is null if one of its branches is
    [InlineData("(flag ? pawn : Upcasts.MissingPawn()) is Pawn")]
    [InlineData("(flag ? Upcasts.MissingPawn() : piece) is Piece")]
    [InlineData("(if flag { pawn } else { Print(1); Upcasts.MissingPawn() }) is Pawn")]
    [InlineData("(when flag { true -> Upcasts.MissingPawn(); else -> pawn }) is Pawn")]
    [InlineData("(when flag { true -> pawn; else -> Upcasts.MissingPawn() }) is Pawn")]
    // The inferred type has the '?' too
    [InlineData("let p = Upcasts.MissingPawn(); p is Piece")]
    [InlineData("var p = Upcasts.MissingPawn(); let q = p; q !is Pawn")]
    [InlineData("Find() is Piece")]
    [InlineData("FindAgain() is Piece")]
    [InlineData("Found is Piece")]
    [InlineData("Holder().Held is Piece")]
    // As the subject of a 'when'
    [InlineData("when Upcasts.MissingPawn() { is Pawn -> 1; else -> 2 }")]
    [InlineData("when Upcasts.MissingPawn() { is Piece -> 1; !is Piece -> 2 }")]
    [InlineData("when Upcasts.MissingPawn() { is Pawn -> 1; is Piece -> 2; is INamed -> 3 }")]
    [InlineData("let p = Upcasts.MissingPawn(); when p { !is Pawn -> 1; else -> 2 }")]
    public void Test_OfANetValueThatMayBeNull_IsNotAlwaysTheSame(string statement)
        => Assert.Empty(DiagnoseWithLibrary(statement));

    [Theory]
    [InlineData("pawn is Piece", "3:6", "true")]
    // The member says that it is not null, or is a constant that is not
    [InlineData("Upcasts.Named is INamed", "3:15", "true")]
    [InlineData("Legacy.Greeting is String", "3:17", "true")]
    [InlineData("Pawn() is Piece", "3:8", "true")]
    [InlineData("legacy.ToString() is String", "3:19", "true")]
    [InlineData("Legacy.IsNull(\"a\") is Bool", "3:20", "true")]
    [InlineData("Legacy.Count(Legacy.Items()) !is Int", "3:30", "false")]
    // The value was converted to a type that is not null
    [InlineData("let p = Upcasts.MissingPawn()!!; p is Pawn", "3:36", "true")]
    [InlineData("Declared() is Pawn", "3:12", "true")]
    [InlineData("Upcasts.MissingPawn() as Pawn is Piece", "3:31", "true")]
    [InlineData("(flag ? pawn : Pawn()) is Pawn", "3:24", "true")]
    [InlineData("when pawn { is Piece -> 1; else -> 2 }", "3:13", "true")]
    public void Test_OfAValueThatIsNotNull_IsAWarning(string statement, string position, string result)
        => Assert.Equal([$"Warning SILK2276 {position}: The result of this test is always '{result}'"], DiagnoseWithLibrary(statement));

    /// <summary><c>field</c> and the parameter of the setter have the type of the property, unless another is written.</summary>
    [Theory]
    [InlineData("get() { Print(field is Pawn); return field }")]
    [InlineData("set(v) { Print(v is Pawn); let w = v; when w { is Piece -> field = v } }")]
    public void Test_InAnAccessorOfAPropertyWithAnInferredType_LooksAtTheType(string accessor)
    {
        var (inType, typeText) = Bind($"class Holder {{\nvar Held = Upcasts.MissingPawn()\n{accessor}\n}}\nfunc Main() {{ }}", LibraryCore);
        var (atTopLevel, topLevelText) = Bind($"\nvar Held = Upcasts.MissingPawn()\n{accessor}\nfunc Main() {{ }}", LibraryCore);

        Assert.Empty(Format(inType.Diagnostics, typeText));
        Assert.Empty(Format(atTopLevel.Diagnostics, topLevelText));
    }

    /// <summary>
    /// The values of a Silk assembly are never null if they are declared with a type without <c>?</c>.
    /// </summary>
    [Fact]
    public void Test_OfAValueFromASilkAssembly_IsAWarning()
    {
        using var library = new SilkLibrary("Lib", """
            namespace Kennel
            public open class Dog { public let Name: String = "a"; public func Find(): Dog = self }
            func Main() { }
            """);
        var (program, text) = Bind("func Main() { }\nfunc F(dog: Kennel.Dog) {\ndog.Find() is Kennel.Dog; dog.Name is String\n}", TestReferences.LoadCore(library.Options));

        Assert.Equal(
            ["Warning SILK2276 3:12: The result of this test is always 'true'", "Warning SILK2276 3:36: The result of this test is always 'true'"],
            Format(program.Diagnostics, text));
    }

    /// <summary>
    /// The value on the right of a <c>??</c> may be null after it, but not the one on the left.
    /// </summary>
    [Theory]
    [InlineData("let p: Pawn? = Pawn(); Print((p ?? Upcasts.MissingPawn()) is Pawn)")]
    [InlineData("let p: Pawn? = Pawn(); Print((p ?? Pawn()) is Pawn)", "Warning SILK2276 3:44: The result of this test is always 'true'")]
    public void Test_OfACoalesce_LooksAtTheRightOperand(string statements, params string[] expected)
        => Assert.Equal(expected, DiagnoseWithLibrary(statements));

    [Fact]
    public void Test_OfANetValue_ThatCanNeverSucceed_IsAnError()
        => Assert.Equal(["Error SILK2275 3:23: A value of type 'Pawn' can never be a 'Queen'"], DiagnoseWithLibrary("Upcasts.MissingPawn() is Queen"));

    /// <summary>A type covers its subtypes for null too, because no <c>is</c> condition matches it.</summary>
    [Fact]
    public void Condition_WhoseTypeAnEarlierOneCovers_IsAWarningForANetValueThatMayBeNull()
        => Assert.Equal(
            ["Warning SILK2046 3:45: 'is Pawn' is already covered by an earlier 'when' entry"],
            DiagnoseWithLibrary("when Upcasts.MissingPawn() { is Piece -> 1; is Pawn -> 2 }"));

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
    [InlineData("x as? Nothing", "3:7", "Nothing", "as?")]
    [InlineData("x is System.Math?", "3:6", "Math", "is")]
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

    /// <summary>Only <c>as</c> with a type without <c>?</c> gives one.</summary>
    [Theory]
    [InlineData("x as? Dog", "Dog?")]
    [InlineData("x as? Dog?", "Dog?")]
    [InlineData("x as Dog?", "Dog?")]
    [InlineData("x as Int?", "Int?")]
    [InlineData("5 as? Int", "Int?")]
    [InlineData("5 as? Any", "Any?")]
    [InlineData("dog as? Dog", "Dog?")]
    [InlineData("null as Int?", "Int?")]
    [InlineData("null as String?", "String?")]
    [InlineData("(x as? Dog) as Dog", "Dog")]
    [InlineData("(x as? Int) as Int", "Int")]
    [InlineData("(x as? Int) as Any", "Any")]
    [InlineData("(x as? Int) as Any?", "Any?")]
    public void Cast_HasATypeThatSaysWhetherItMayBeNull(string cast, string type)
        => Assert.Equal([$"Error SILK2009 3:{cast.Length + 25}: Cannot convert type '{type}' to 'Loud'"], Diagnose($"let a = {cast}; let b: Loud = a"));

    /// <summary>An error about the result covers the whole cast.</summary>
    [Fact]
    public void CastOfNull_HasTheSyntaxOfTheCast()
    {
        const string Cast = "null as String?";
        var (_, diagnostics, text) = Analyze(InF($"let a: String = {Cast}"));
        Assert.Equal(Cast, text.Text.Substring(Assert.Single(diagnostics).Span.Start, Assert.Single(diagnostics).Span.Length));
    }

    /// <summary>Only <c>as T?</c> gives <c>null</c> a type.</summary>
    [Theory]
    [InlineData("null as String", "Error SILK2353 3:1: 'null' cannot be converted to 'String'; only a nullable type can hold it")]
    [InlineData("null as Int", "Error SILK2353 3:1: 'null' cannot be converted to 'Int'; only a nullable type can hold it")]
    [InlineData("null as? String", "Error SILK2355 3:1: 'null' has no type; write a value here instead")]
    [InlineData("null is String?", "Error SILK2355 3:1: 'null' has no type; write a value here instead")]
    public void Null_HasNoTypeInATestOrAnotherCast(string expression, string expected)
        => Assert.Equal([expected], Diagnose(expression));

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
    [InlineData("x as Dog.Name?", "3:10", "Dog", "Name")]
    public void MemberAfterTheTypeOfACast_SuggestsParentheses(string cast, string position, string type, string member)
        => Assert.Equal(
            [$"Error SILK2279 {position}: '{type}' has no nested type '{member}'; use '(... as {type}).{member}' to read the member"],
            Diagnose(cast));

    /// <summary>The result of <c>as?</c> may be null.</summary>
    [Fact]
    public void MemberAfterTheTypeOfASafeCast_SuggestsASafeCall()
        => Assert.Equal(
            ["Error SILK2279 3:11: 'Dog' has no nested type 'Name'; use '(... as? Dog)?.Name' to read the member"],
            Diagnose("x as? Dog.Name"));

    /// <summary>The value may not be of the type, so the test for it comes first.</summary>
    [Theory]
    [InlineData("animal is Dog.Name", "3:15", "Dog", "Name")]
    [InlineData("animal !is Dog.Hi", "3:16", "Dog", "Hi")]
    [InlineData("animal is Dog.Name.Length", "3:15", "Dog", "Name")]
    [InlineData("when animal { is Dog.Name -> 1 }", "3:22", "Dog", "Name")]
    [InlineData("when animal { !is Dog.Name -> 1 }", "3:23", "Dog", "Name")]
    [InlineData("x is System.IO.Stream.Length", "3:23", "System.IO.Stream", "Length")]
    public void MemberAfterTheTypeOfATest_SuggestsTheTestAndACast(string test, string position, string type, string member)
        => Assert.Equal(
            [$"Error SILK2279 {position}: '{type}' has no nested type '{member}'; test for '{type}' and use '(... as {type}).{member}' to read the member"],
            Diagnose(test));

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
    [InlineData("animal is Dog.Nope", "Error SILK2014 3:11: The type 'Dog.Nope' could not be found")]
    [InlineData("x is System.DayOfWeek.Friday", "Error SILK2014 3:6: The type 'System.DayOfWeek.Friday' could not be found")]
    [InlineData("x is Unit.ToString", "Error SILK2014 3:6: The type 'Unit.ToString' could not be found")]
    [InlineData("animal is Animal.Secret", "Error SILK2066 3:18: 'Secret' is private and cannot be used here")]
    [InlineData("animal as Animal.Secret", "Error SILK2066 3:18: 'Secret' is private and cannot be used here")]
    [InlineData("x as Nope", "Error SILK2014 3:6: The type 'Nope' could not be found")]
    [InlineData("nope is Dog", "Error SILK2001 3:1: The name 'nope' does not exist in the current context")]
    [InlineData("Main() is Dog", "Error SILK2016 3:1: An expression of type 'Unit' does not produce a value")]
    [InlineData("x as? Nope", "Error SILK2014 3:7: The type 'Nope' could not be found")]
    [InlineData("x is Nope?", "Error SILK2014 3:6: The type 'Nope' could not be found")]
    [InlineData("nope as? Dog", "Error SILK2001 3:1: The name 'nope' does not exist in the current context")]
    [InlineData("nope as Dog?", "Error SILK2001 3:1: The name 'nope' does not exist in the current context")]
    [InlineData("Main() as? Dog", "Error SILK2016 3:1: An expression of type 'Unit' does not produce a value")]
    [InlineData("x as Unit?", "Error SILK2356 3:6: 'Unit' cannot be made nullable")]
    [InlineData("x as? (Nothing?)", "Error SILK2356 3:8: 'Nothing' cannot be made nullable")]
    [InlineData("x is System.Collections.Generic.List<Int>?", "Error SILK2015 3:6: A generic type is not yet supported by the compiler")]
    [InlineData("x as? ((Int) -> Int)?", "Error SILK2015 3:8: A function type is not yet supported by the compiler")]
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

    /// <summary>An object of a class that a header extends although it cannot may be of a subclass, which can have any interface.</summary>
    [Theory]
    [InlineData("animal is Pet")]
    [InlineData("animal !is Pet")]
    [InlineData("animal as Pet")]
    [InlineData("pet is Animal")]
    [InlineData("pet as Animal")]
    [InlineData("animal === pet")]
    [InlineData("pet !== animal")]
    [InlineData("when animal { is Pet -> 1 }")]
    public void ClassThatAHeaderExtendsWithoutOpen_ReportsNothingMore(string test)
        => AssertErrors(
            $"interface Pet; class Animal\nclass Dog : Animal(), Pet\nfunc Main() {{ }}; func F(animal: Animal, pet: Pet) {{ {test} }}",
            "SILK2186 2:13: Class 'Animal' is final and cannot be extended; declare it 'open' to allow subclasses");

    [Theory]
    [InlineData("class Dog : Other(), Animal(), Pet", "SILK2188 2:22: Class 'Dog' can have only one base class; it already extends 'Other'")]
    [InlineData("struct Dog : Animal, Pet", "SILK2221 2:14: 'Dog' can list only interfaces, and 'Animal' is not an interface")]
    [InlineData("struct Dog : Animal(), Pet", "SILK2111 2:20: A struct can list only interfaces after ':'")]
    public void ClassThatAWrongHeaderLists_ReportsNothingMore(string header, string error)
        => AssertErrors($"interface Pet; class Animal; open class Other\n{header}\nfunc Main() {{ }}; func F(animal: Animal) {{ animal is Pet }}", error);

    [Fact]
    public void MemberOfAClassThatAHeaderExtendsWithoutOpen_MayImplementOneOfAnInterface()
        => AssertErrors(
            """
            interface Pet; class Animal
            class Dog : Animal(), Pet
            interface I { func F(): Animal }; interface J { func F(): Pet }
            class C : I, J { override func F() = Dog() }
            func Main() { }
            """,
            "SILK2186 2:13: Class 'Animal' is final and cannot be extended; declare it 'open' to allow subclasses");

    /// <summary>A property with a setter has exactly the type of the one that it implements, so no subclass fits both.</summary>
    [Theory]
    [InlineData("var", "var")]
    [InlineData("let", "var")]
    [InlineData("var", "let")]
    public void PropertyOfAClassThatAHeaderExtendsWithoutOpen_CannotImplementOneOfAnInterface_IfOneHasASetter(string inI, string inJ)
        => AssertErrors(
            $$"""
            interface Pet; class Animal
            class Dog : Animal(), Pet
            interface I { {{inI}} F: Animal }; interface J { {{inJ}} F: Pet }
            abstract class C : I, J { func H() { F } }
            func Main() { }
            """,
            "SILK2186 2:13: Class 'Animal' is final and cannot be extended; declare it 'open' to allow subclasses",
            $"SILK2225 4:23: 'C' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n3:19: 'I.F' is declared here\n3:50: 'J.F' is declared here\n4:23: To have both, implement them explicitly, as 'override {inI} I.F: Animal' and 'override {inJ} J.F: Pet'");

    /// <summary>What is wrong whatever the header says is reported as well.</summary>
    [Theory]
    [InlineData("animal == pet", "SILK2020 3:70: Operator '==' cannot be applied to operands of type 'Animal' and 'Pet'")]
    [InlineData("animal is Cat", "SILK2275 3:70: A value of type 'Animal' can never be a 'Cat'")]
    [InlineData("cat is Pet", "SILK2275 3:67: A value of type 'Cat' can never be a 'Pet'")]
    public void OtherErrorBesideAClassThatIsNotOpen_IsReported(string test, string error)
        => AssertErrors(
            $"interface Pet; class Animal; class Cat\nclass Dog : Animal(), Pet\nfunc Main() {{ }}; func F(animal: Animal, pet: Pet, cat: Cat) {{ {test} }}",
            "SILK2186 2:13: Class 'Animal' is final and cannot be extended; declare it 'open' to allow subclasses",
            error);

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
    [InlineData("when x { !is Dog -> 1; is Dog -> 2 }", "Warning SILK2276 3:24: The result of this test is always 'true'")]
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
