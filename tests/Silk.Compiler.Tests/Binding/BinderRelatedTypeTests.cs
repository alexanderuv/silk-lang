using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// How overloads, branches and comparisons treat classes and interfaces of the program that are related, and those
/// that are not.
/// </summary>
public sealed class BinderRelatedTypeTests
{
    // Main and the header of Test are on the second line, so the body of Test starts on the third.
    private const string Types = """
        interface Named { }; interface Shape { }; interface Solid : Shape { }; open class Animal : Named { }; class Dog : Animal() { }; class Cat : Animal() { }; class Rect : Shape, Named { }; class Ball : Solid { }; abstract class Base { }; struct Point(let X: Int)
        func Main() { }; func Test(c: Bool, any: Any, named: Named, shape: Shape, solid: Solid, animal: Animal, dog: Dog, cat: Cat, rect: Rect, ball: Ball, base: Base, point: Point) {

        """;

    private static string InTest(string statement) => $"{Types}{statement}\n}}";

    /// <summary>Binds <paramref name="source"/>, asserting that nothing is reported, and returns the only statement of Test.</summary>
    private static BoundStatement BindTest(string source)
    {
        var test = Assert.Single(AssertNoDiagnostics(source).Functions, static function => function.Symbol.Name == "Test");
        Assert.NotNull(test.Body);
        return Assert.Single(test.Body.Statements);
    }

    /// <summary>Binds <paramref name="value"/> as the initializer of a local, asserting that nothing is reported.</summary>
    private static BoundExpression BindValue(string value)
    {
        var local = Assert.IsType<BoundVariableDeclaration>(BindTest(InTest($"let x = {value}")));
        Assert.NotNull(local.Initializer);
        return local.Initializer;
    }

    /// <summary>
    /// The most specific of the parameter types that fit is chosen, whatever the order of the overloads.
    /// </summary>
    [Theory]
    [InlineData("dog", "Any Animal", "Animal")]
    [InlineData("dog", "Any Animal Dog", "Dog")]
    [InlineData("animal", "Any Animal Dog", "Animal")]
    [InlineData("cat", "Any Animal Dog", "Animal")]
    [InlineData("dog", "Any Named", "Named")]
    [InlineData("dog", "Any Named Animal", "Animal")]
    [InlineData("ball", "Any Shape Solid", "Solid")]
    [InlineData("solid", "Any Shape Named", "Shape")]
    [InlineData("rect", "Shape Named Rect", "Rect")]
    [InlineData("rect as Named", "Shape Named", "Named")]
    [InlineData("named", "Any Animal", "Any")]
    // A conditional fits what each of its branches fits, also without a common type
    [InlineData("c ? dog : animal", "Any Animal Dog", "Animal")]
    [InlineData("c ? dog : cat", "Any Named Animal Dog", "Animal")]
    [InlineData("c ? dog : rect", "Any Named Shape Animal", "Named")]
    [InlineData("c ? dog : ball", "Named Shape Any", "Any")]
    public void Overload_WithTheMostSpecificType_IsChosen(string argument, string parameterTypes, string chosen)
    {
        var types = parameterTypes.Split(' ');
        foreach (var order in (IEnumerable<string>[])[types, types.Reverse()])
        {
            var overloads = string.Concat(order.Select(static type => $"func F(x: {type}) {{ }}\n"));
            var statement = Assert.IsType<BoundExpressionStatement>(BindTest($"{InTest($"F({argument})")}\n{overloads}"));
            var call = Assert.IsType<BoundCallExpression>(statement.Expression);
            Assert.Equal(chosen, Assert.Single(call.Function.Parameters).Type.Name);
        }
    }

    [Theory]
    [InlineData("rect", "")]
    [InlineData("rect", "func F(x: Any) { }")] // Less specific than either
    [InlineData("c ? rect : rect", "")]
    public void Overloads_OfTwoUnrelatedInterfaces_AreAmbiguous(string argument, string other) => AssertErrors(
        $"{InTest($"F({argument})")}\nfunc F(x: Named) {{ }}\nfunc F(x: Shape) {{ }}\n{other}",
        "SILK2056 3:1: The call to 'F' is ambiguous between 2 overloads\n5:6: Candidate: F(x: Named)\n6:6: Candidate: F(x: Shape)");

    /// <summary>
    /// The common type is that of the branch that the others convert to, whatever the order of the branches.
    /// </summary>
    [Theory]
    [InlineData("dog", "animal", "Animal")]
    [InlineData("dog", "named", "Named")]
    [InlineData("rect", "shape", "Shape")]
    [InlineData("solid", "shape", "Shape")]
    [InlineData("rect", "any", "Any")]
    [InlineData("shape", "any", "Any")]
    public void Branches_HaveTheTypeThatTheOtherConvertsTo(string narrow, string wide, string type)
    {
        foreach (var (first, second) in ((string, string)[])[(narrow, wide), (wide, narrow)])
        {
            Assert.Equal(type, BindValue($"if c {{ {first} }} else {{ {second} }}").Type.Name);
            Assert.Equal(type, BindValue($"c ? {first} : {second}").Type.Name);
            Assert.Equal(type, BindValue($"when {{ c -> {first}; else -> {second} }}").Type.Name);
        }
    }

    [Fact]
    public void ThreeBranches_HaveTheTypeOfTheOneThatTheOthersConvertTo()
    {
        Assert.Equal("Animal", BindValue("when { c -> dog; !c -> cat; else -> animal }").Type.Name);
        Assert.Equal("Animal", BindValue("c ? dog : c ? cat : animal").Type.Name);
    }

    [Theory]
    [InlineData("dog", "cat", "Dog", "Cat")] // Both extend Animal
    [InlineData("rect", "dog", "Rect", "Dog")] // Both implement Named
    [InlineData("shape", "named", "Shape", "Named")]
    [InlineData("cat", "shape", "Cat", "Shape")]
    public void Branches_OfUnrelatedTypes_AreAnError(string first, string second, string firstType, string secondType)
    {
        string Error(string at, string construct) => $"SILK2034 {at}: The branches of '{construct}' have incompatible types '{firstType}' and '{secondType}'";

        AssertErrors(InTest($"let x = if c {{ {first} }} else {{ {second} }}"), Error("3:9", "if"));
        AssertErrors(InTest($"let x = c ? {first} : {second}"), Error("3:11", "? :"));
        AssertErrors(InTest($"let x = when {{ c -> {first}; else -> {second} }}"), Error("3:9", "when"));
    }

    /// <summary>
    /// Where a type is expected, each branch converts to it, and the branches need no common type.
    /// </summary>
    [Theory]
    [InlineData("Animal", "dog", "cat")]
    [InlineData("Named", "dog", "rect")]
    [InlineData("Shape", "rect", "ball")]
    [InlineData("Any", "shape", "dog")]
    [InlineData("Any", "point", "dog")]
    [InlineData("Any", "1", "cat")]
    public void Branches_ConvertToTheExpectedType(string expected, string first, string second)
    {
        foreach (var value in (string[])[$"if c {{ {first} }} else {{ {second} }}", $"c ? {first} : {second}", $"when {{ c -> {first}; else -> {second} }}"])
        {
            AssertNoDiagnostics(InTest($"let x: {expected} = {value}"));
            AssertNoDiagnostics(InTest($"var x: {expected} = any as {expected}\nx = {value}"));
            AssertNoDiagnostics($"{InTest($"F({value}); G({value})")}\nfunc F(x: {expected}) {{ }}\nfunc G(x: {expected}): {expected} = x");
        }
    }

    [Fact]
    public void BranchThatDoesNotConvertToTheExpectedType_IsReportedItself()
    {
        AssertErrors(InTest("let x: Shape = c ? rect : dog"), "SILK2009 3:27: Cannot convert type 'Dog' to 'Shape'");
        AssertErrors(
            InTest("let x: Animal = when { c -> rect; !c -> dog; else -> \"a\" }"),
            "SILK2009 3:29: Cannot convert type 'Rect' to 'Animal'",
            "SILK2009 3:54: Cannot convert type 'String' to 'Animal'");
    }

    /// <summary>
    /// The operands of <c>==</c> convert to the wider of their types and stay in their order, so that
    /// <c>Equals</c> of the left one is called.
    /// </summary>
    [Theory]
    [InlineData("dog", "animal", "Animal")]
    [InlineData("dog", "named", "Named")]
    [InlineData("solid", "shape", "Shape")]
    [InlineData("rect", "any", "Any")]
    [InlineData("dog", "dog", "Dog")]
    public void Equality_ComparesAsTheWiderType(string narrow, string wide, string type)
    {
        foreach (var op in (string[])["==", "!="])
        {
            foreach (var (left, right) in ((string, string)[])[(narrow, wide), (wide, narrow)])
            {
                var comparison = Assert.IsType<BoundBinaryExpression>(BindValue($"{left} {op} {right}"));
                Assert.Equal((type, type), (comparison.Left.Type.Name, comparison.Right.Type.Name));
                Assert.Equal((left, right), (NameOf(comparison.Left), NameOf(comparison.Right)));
            }
        }

        static string NameOf(BoundExpression operand)
            => Assert.IsType<BoundParameterExpression>(operand is BoundConversionExpression { Operand: var converted } ? converted : operand).Parameter.Name;
    }

    [Theory]
    [InlineData("dog", "cat", "Dog", "Cat")]
    [InlineData("shape", "named", "Shape", "Named")]
    [InlineData("animal", "shape", "Animal", "Shape")] // A subclass may implement it, but Animal does not
    [InlineData("dog", "point", "Dog", "Point")]
    [InlineData("named", "1", "Named", "Int")]
    public void Equality_OfUnrelatedTypes_IsAnError(string left, string right, string leftType, string rightType)
    {
        foreach (var op in (string[])["==", "!="])
        {
            AssertErrors(
                InTest($"let x = {left} {op} {right}"),
                $"SILK2020 3:{10 + left.Length}: Operator '{op}' cannot be applied to operands of type '{leftType}' and '{rightType}'");
        }

        AssertErrors(
            InTest($"when {left} {{ {right} -> {{ }}; else -> {{ }} }}"),
            $"SILK2020 3:{9 + left.Length}: Operator '==' cannot be applied to operands of type '{leftType}' and '{rightType}'");
    }

    [Theory]
    [InlineData("animal", "dog")]
    [InlineData("dog", "animal")]
    [InlineData("named", "dog")]
    [InlineData("shape", "rect")]
    [InlineData("any", "1")]
    [InlineData("any", "\"a\"")]
    [InlineData("any", "dog")]
    [InlineData("any", "point")]
    [InlineData("any", "true")]
    public void ConditionOfAWhen_CanHaveATypeRelatedToThatOfTheSubject(string subject, string condition)
        => AssertNoDiagnostics(InTest($"when {subject} {{ {condition} -> {{ }}; else -> {{ }} }}"));

    /// <summary>Only a <c>Bool</c> subject is covered by <c>true</c> and <c>false</c>.</summary>
    [Fact]
    public void WhenOnAny_NeedsElse_AlsoAfterBothBools()
        => AssertErrors(
            InTest("let x = when any { true -> 1; false -> 2 }"),
            "SILK2042 3:9: 'when' must have an 'else' branch when its value is used, unless its entries cover every value");

    /// <summary>
    /// An object can have both types when one is a subtype of the other, or when a subclass may implement the interface.
    /// </summary>
    [Theory]
    [InlineData("dog", "dog")]
    [InlineData("dog", "animal")]
    [InlineData("dog", "named")]
    [InlineData("animal", "shape")]
    [InlineData("base", "shape")]
    [InlineData("named", "shape")]
    [InlineData("solid", "shape")]
    public void ReferenceEquality_OfTypesThatOneObjectCanHave_ComparesTheReferences(string first, string second)
    {
        foreach (var (left, right) in ((string, string)[])[(first, second), (second, first)])
        {
            var comparison = Assert.IsType<BoundBinaryExpression>(BindValue($"{left} === {right}"));
            Assert.Equal(BoundBinaryOperatorKind.ReferenceEqual, comparison.Operator.Kind);
            Assert.IsType<BoundParameterExpression>(comparison.Left);
            Assert.IsType<BoundParameterExpression>(comparison.Right);
            Assert.Same(TypeSymbol.Bool, comparison.Type);
        }
    }

    [Theory]
    [InlineData("dog", "shape", "Dog", "Shape")] // Dog is final
    [InlineData("dog", "cat", "Dog", "Cat")]
    [InlineData("animal", "rect", "Animal", "Rect")]
    [InlineData("point", "named", "Point", "Named")] // A struct is not an object
    [InlineData("any", "dog", "Any", "Dog")] // Not every value of type Any is an object
    public void ReferenceEquality_OfOtherTypes_IsAnError(string first, string second, string firstType, string secondType)
    {
        foreach (var op in (string[])["===", "!=="])
        {
            AssertErrors(InTest($"let x = {first} {op} {second}"), Error(first, firstType, secondType));
            AssertErrors(InTest($"let x = {second} {op} {first}"), Error(second, secondType, firstType));

            string Error(string left, string leftType, string rightType)
                => $"SILK2020 3:{10 + left.Length}: Operator '{op}' cannot be applied to operands of type '{leftType}' and '{rightType}'";
        }
    }

    /// <summary>
    /// The unknown base type of a class is its only error, since the class may be related to every type here.
    /// </summary>
    [Fact]
    public void ClassWithAnUnknownBaseType_ReportsNothingElse() => AssertErrors(
        $$"""
        {{InTest("""
            let x = Lost()
            let a = c ? x : animal
            let b = c ? named : x
            let d: Shape = c ? x : rect
            let e = when animal { x -> 1; else -> 2 }
            let f = x == named || animal != x || x === shape || animal === x
            F(x)
            F(c ? x : dog)
            """)}}
        class Lost : Missing()
        func F(x: Named) { }
        func F(x: Shape) { }
        """,
        "SILK2014 12:14: The type 'Missing' could not be found");

    /// <summary>
    /// Which overload a call is for is not known when an argument, or a branch of one, has a class whose base type is not
    /// known, whatever the type of the whole argument: neither an ambiguity nor the type of the call is reported.
    /// </summary>
    [Theory]
    [InlineData("F(c ? lost : rect)")]
    [InlineData("F(c ? rect : lost)")]
    [InlineData("F(if c { rect } else { lost })")]
    [InlineData("F(if c { c ? rect : lost } else { rect })")]
    [InlineData("F(when { c -> rect; !c -> { let x = 1; lost }; else -> rect })")]
    [InlineData("F(when { c -> rect; else -> lost })")]
    [InlineData("F(c ? rect : c ? rect : lost)")]
    [InlineData("F(c ? rect : cycle)")]
    [InlineData("Calls().F(c ? lost : rect)")]
    [InlineData("Calls(c ? lost : rect)")]
    [InlineData("Two(c ? lost : rect, c ? 1 : 2)")]
    [InlineData("Max(lost, .Max(1.5, 2.5))")] // The literals fit Double, but not Decimal
    [InlineData("Top(lost, .Max(1.5, 2.5))")]
    [InlineData("Same(lost, .Parse(1))", "SILK2007 3:64: Argument for parameter 's' of 'Int.Parse': cannot convert type 'Int' to 'String'\n3:64: use a template to convert it")] // Both take an Int
    [InlineData("Two(lost, c ? 1 : 2)")] // The literals fit Long and Double
    [InlineData("let s: String = G(c ? lost : rect)")] // G(Named), which gives an Int, is chosen if Lost is Named
    [InlineData("let s: String = G(c ? lost : animal)")]
    public void CallWithAnUnknownBaseType_IsForNoKnownOverload(string statement, params string[] others) => AssertErrors(
        $$"""
        {{InTest($"let lost = Lost(); let cycle = any as Cycle; {statement}")}}
        class Lost : Missing { }
        interface Cycle : Cycle { }
        func F(x: Named) { }
        func F(x: Shape) { }
        func G(x: Named): Int = 1
        func G(x: Any): String = "any"
        func Two(x: Any, n: Long) { }
        func Two(x: Shape, n: Double) { }
        func Max(x: Named, n: System.Decimal) { }
        func Max(x: Shape, n: Double) { }
        func Top(x: Any, n: Double) { }
        func Top(x: Named, n: System.Decimal) { }
        func Same(x: Named, n: Int) { }
        func Same(x: Shape, n: Int) { }
        class Calls {
            init() { }
            init(x: Named) { }
            init(x: Shape) { }
            func F(x: Named) { }
            func F(x: Shape) { }
        }
        """,
        ["SILK2014 5:14: The type 'Missing' could not be found", "SILK2189 6:19: The base types of 'Cycle' lead back to 'Cycle'", .. others]);

    /// <summary>
    /// The choice does not rely on the unknown base type when the chosen overload takes the class itself, when there is
    /// only one, or when every overload that accepts the arguments takes the value as <c>Any</c>.
    /// </summary>
    [Theory]
    [InlineData("F(c ? lost : lost)")]
    [InlineData("G(c ? lost : rect)")]
    // A value cast to Any fits no other type, whatever Lost is
    [InlineData("H(5 as Any, lost)")]
    [InlineData("H(5 as Any, c ? lost : rect)")]
    [InlineData("H(c ? 5 as Any : 2, lost)")]
    [InlineData("F(part as Any)")]
    public void CallWithAnUnknownBaseType_IsForTheOverloadThatDoesNotRelyOnIt(string call) => AssertErrors(
        $$"""
        {{InTest($"let lost = Lost(); let part = Part(1); let s: String = {call}")}}
        class Lost : Missing { }; struct Part(let X: Int) : Gone
        func F(x: Any): Int = 0
        func F(x: Named): Int = 1
        func F(x: Lost): Int = 2
        func G(x: Named): Int = 3
        func H(x: Any, y: Any): Int = 4
        func H(x: Int, y: Named): Int = 5
        """,
        "SILK2014 5:14: The type 'Missing' could not be found",
        "SILK2014 5:53: The type 'Gone' could not be found",
        "SILK2009 3:56: Cannot convert type 'Int' to 'String'\n3:56: use a template to convert it");
}
