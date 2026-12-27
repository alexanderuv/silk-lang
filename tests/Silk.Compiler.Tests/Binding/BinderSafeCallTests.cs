using Silk.Compiler.Binding;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Safe calls <c>a?.b</c>: their type, what they need on the left, and the error of what is not yet supported.
/// </summary>
public sealed class BinderSafeCallTests
{
    private const string Declarations = """
        struct P(var X: Int, let Y: Int?) { mutating func Set(): Int { X = 1; return X } }
        class A(let Text: String, let Maybe: String?, let Item: P?) { func Get(n: Long): Int = 1; func None() { } }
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
    public void ErrorBesideASafeCall_IsTheOnlyOne(string statement, string error) => AssertErrorsIn(statement, error);

    [Theory]
    [InlineData("let x = a?.Item?.X", 16, "A chain of safe calls")]
    [InlineData("let x = (a?.Item)?.X", 18, "A chain of safe calls")]
    [InlineData("a?.None()", 1, "A safe call as a statement")]
    [InlineData("let x = a?.None()", 9, "A safe call of a member without a value")]
    [InlineData("p?.X = 1", 1, "Assigning to a safe call")]
    [InlineData("p?.X++", 1, "Assigning to a safe call")]
    [InlineData("let x = p?.Set()", 12, "Changing a struct that may be null")]
    [InlineData("let x = sure?.Text", 13, "'?.' on a value whose type is not nullable")]
    public void RestOfV8_IsNotYetSupported(string statement, int column, string what)
        => AssertErrorsIn(statement, $"SILK2015 4:{column}: {what} is not yet supported by the compiler");
}
