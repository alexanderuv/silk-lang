using Silk.Compiler.Binding;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Safe calls <c>a?.b</c> and <c>a?[i]</c>: their type, what they need on the left, and the error of what is not yet supported.
/// </summary>
public sealed class BinderSafeCallTests
{
    private const string Declarations = """
        struct P(var X: Int, let Y: Int?) { mutating func Set(): Int { X = 1; return X } }
        class A(let Text: String, let Maybe: String?, let Item: P?, let Next: A?) { func Get(n: Long): Int = 1; func None() { } }
        func F(a: A?, p: P?, n: Int?, s: String?, any: Any?, d: DayOfWeek?, sure: A) {
        """;

    /// <summary>
    /// Binds <paramref name="statement"/>, which is in line 4.
    /// </summary>
    private static void AssertErrorsIn(string statement, params string[] expected)
        => AssertErrors($"{Declarations}\n{statement} }}\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("a?.Text", "String?")]
    [InlineData("a?.Maybe", "String?")]
    [InlineData("a?.Item", "P?")]
    [InlineData("a?.Get(1)", "Int?")]
    [InlineData("sure.Item?.X", "Int?")]
    [InlineData("p?.Y", "Int?")]
    [InlineData("p?.ToString()", "String?")]
    [InlineData("n?.ToLong()", "Long?")]
    [InlineData("n?.ToString()", "String?")]
    [InlineData("s?.Length", "Int?")]
    [InlineData("s?.ToCharArray()", "Array<Char>?")]
    [InlineData("any?.Equals(1)", "Bool?")]
    [InlineData("d?.CompareTo(DayOfWeek.Friday)", "Int?")]
    [InlineData("a?.Item?.X", "Int?")]
    [InlineData("a?.Item?.Y", "Int?")]
    [InlineData("(a?.Item)?.X", "Int?")]
    [InlineData("a?.Next?.Text?.Length?.ToLong()", "Long?")]
    [InlineData("s?[0]", "Char?")]
    [InlineData("s?.ToCharArray()?[0]", "Char?")]
    [InlineData("s?.Split(\" \")?[0]?[0]", "Char?")]
    [InlineData("a?.Maybe?[0]?.ToString()", "String?")]
    // The '?' is not doubled where the receiver has parentheses either (rule 3.7.2).
    [InlineData("(a)?.Maybe", "String?")]
    public void SafeCall_HasTheNullableTypeOfTheMember(string expression, string type)
    {
        var program = AssertNoDiagnostics($"{Declarations}\nlet x = {expression} }}\nfunc Main() {{ }}");

        var function = program.Functions.Single(static function => function.Symbol.Name == "F");
        var declaration = Assert.IsType<BoundVariableDeclaration>(Assert.Single(function.Block.Statements));
        Assert.IsType<BoundSafeCallExpression>(declaration.Initializer);
        Assert.Equal(type, declaration.Variable.Type.Name);
    }

    [Theory]
    [InlineData("let x = Math?.PI", 13, "Math", "type")]
    [InlineData("let x = Math?.Max(1, 2)", 13, "Math", "type")]
    [InlineData("let x = System.Math?.Max(1, 2)", 20, "System.Math", "type")]
    [InlineData("let x = A?.Get(1)", 10, "A", "type")]
    [InlineData("let x = System?.Math", 15, "System", "namespace")]
    [InlineData("let x = System.Text?.Rune", 20, "System.Text", "namespace")]
    [InlineData("A?.Text = \"a\"", 2, "A", "type")]
    public void NameOfNoValue_CannotBeBeforeASafeCall(string statement, int column, string name, string kind)
        => AssertErrorsIn(statement, $"SILK2357 4:{column}: '?.' needs a value on its left, but '{name}' is a {kind}");

    [Theory]
    [InlineData("let x = A?[0]", 10, "A", "type")]
    [InlineData("let x = System.Text?[0]", 20, "System.Text", "namespace")]
    [InlineData("String?[0] = 'a'", 7, "String", "type")]
    public void NameOfNoValue_CannotBeBeforeASafeSubscript(string statement, int column, string name, string kind)
        => AssertErrorsIn(statement, $"SILK2357 4:{column}: '?[' needs a value on its left, but '{name}' is a {kind}");

    // A name that is also that of a type means the value.
    [Fact]
    public void ValueWithTheNameOfItsType_IsMeant()
        => AssertNoDiagnostics("""
            class Shape { let Name: String = "a" }
            class Holder(let Shape: Shape?) { func F() = Shape?.Name }
            func Main() { }
            """);

    [Theory]
    [InlineData("let x = missing?.Get(1)", "SILK2001 4:9: The name 'missing' does not exist in the current context")]
    [InlineData("let x = missing.Value?.Get(1)", "SILK2001 4:9: The name 'missing' does not exist in the current context")]
    [InlineData("let x = a?.Get(missing)", "SILK2001 4:16: The name 'missing' does not exist in the current context")]
    [InlineData("let x = a.Item?.X", "SILK2351 4:11: Cannot use 'Item' on a value of type 'A?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("let x = a?.Item.X", "SILK2351 4:17: Cannot use 'X' on a value of type 'P?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("let x = a?.None", "SILK2084 4:12: 'A.None' is a method and must be called")]
    // The error is at the first member after a '.', and names the nullable type before it (rule 7.4).
    [InlineData("a?.Next.Text.Length", "SILK2351 4:9: Cannot use 'Text' on a value of type 'A?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("a?.Text.Length", "SILK2351 4:9: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("a?.Next?.Item.X", "SILK2351 4:15: Cannot use 'X' on a value of type 'P?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("a?.Next?.Text[0]", "SILK2352 4:1: Cannot index a value of type 'String?' because it may be null; use '?[', '!!' or check for null first")]
    [InlineData("s?[0].ToString()", "SILK2351 4:7: Cannot use 'ToString' on a value of type 'Char?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("a?.Next?.Missing?.Text", "SILK2065 4:10: The type 'A' has no member named 'Missing'")]
    [InlineData("a?.Next?.Missing()?.Get(missing)?[0]", "SILK2065 4:10: The type 'A' has no member named 'Missing'")]
    [InlineData("a?.Next?.Get(\"x\")", "SILK2007 4:14: Argument for parameter 'n' of 'A.Get': cannot convert type 'String' to 'Long'")]
    [InlineData("a?[0]", "SILK2090 4:2: A value of type 'A' cannot be indexed")]
    [InlineData("s?[true]", "SILK2007 4:4: Argument for parameter 'index' of 'String.subscript': cannot convert type 'Bool' to 'Int'")]
    [InlineData("s?[missing]", "SILK2001 4:4: The name 'missing' does not exist in the current context")]
    [InlineData("missing?[0]", "SILK2001 4:1: The name 'missing' does not exist in the current context")]
    [InlineData("null?[0]", "SILK2355 4:1: 'null' has no type here; use it where a nullable type is expected")]
    [InlineData("Int.TryParse(\"1\", &s?[0])", "SILK2093 4:20: '&' needs a variable, and a safe call is not one")]
    public void ErrorBesideASafeCall_IsTheOnlyOne(string statement, string error) => AssertErrorsIn(statement, error);

    // A safe call of a method that returns nothing has no value either (rule 7.4).
    [Theory]
    [InlineData("let u = a?.None()", 9)]
    [InlineData("let u = a?.Next?.None()", 9)]
    [InlineData("Print(a?.None())", 7)]
    [InlineData("Print(\"${a?.None()}\")", 10)]
    [InlineData("let x = a?.None() == null", 9)]
    [InlineData("a?.None()?.Text", 1)]
    [InlineData("a?.None().Text", 1)]
    [InlineData("a?.None()?[0]", 1)]
    public void SafeCallWithoutAValue_IsNone(string statement, int column)
        => AssertErrorsIn(statement, $"SILK2016 4:{column}: An expression of type 'Unit' does not produce a value");

    [Theory]
    [InlineData("a?.None()")]
    [InlineData("a?.Get(1)")]
    [InlineData("a?.Next?.None()")]
    [InlineData("a?.Text")]
    [InlineData("s?[0]")]
    [InlineData("if true { a?.None() }")]
    [InlineData("true ? a?.None() : sure.None()")]
    public void SafeCall_IsAStatement(string statement) => AssertNoDiagnostics($"{Declarations}\n{statement} }}\nfunc Main() {{ }}");

    [Fact]
    public void ExpressionBody_ThatIsASafeCallWithoutAValue_GivesUnit()
    {
        var program = AssertNoDiagnostics($"{Declarations} }}\nfunc G(a: A?) = a?.None()\nfunc Main() {{ }}");

        Assert.Equal("Unit", program.Functions.Single(static function => function.Symbol.Name == "G").Symbol.ReturnType.Name);
    }

    [Theory]
    [InlineData("p?.X = 1", 1, "Assigning to a safe call")]
    [InlineData("p?.X++", 1, "Assigning to a safe call")]
    [InlineData("a?.Item?.X = 1", 1, "Assigning to a safe call")]
    [InlineData("s?[0] = 'a'", 1, "Assigning to a safe call")]
    [InlineData("s?[0]++", 1, "Assigning to a safe call")]
    [InlineData("let x = p?.Set()", 12, "Changing a struct that may be null")]
    [InlineData("a?.Item?.Set()", 10, "Changing a struct that may be null")]
    [InlineData("let x = sure.Text?[0]", 18, "'?[' on a value whose type is not nullable")]
    [InlineData("let x = sure?.Text", 13, "'?.' on a value whose type is not nullable")]
    public void RestOfV8_IsNotYetSupported(string statement, int column, string what)
        => AssertErrorsIn(statement, $"SILK2015 4:{column}: {what} is not yet supported by the compiler");
}
