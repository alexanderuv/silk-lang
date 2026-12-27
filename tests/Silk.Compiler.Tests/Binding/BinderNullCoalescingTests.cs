using Silk.Compiler.Binding;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The type of <c>a ?? b</c> and of a conditional with a branch that may be null (rules 5.9.2 and 7.6), and their errors.
/// </summary>
public sealed class BinderNullCoalescingTests
{
    private const string Declarations = """
        interface Shape { }
        class Circle : Shape { }
        class Square : Shape { }
        func U() { }
        func Two(n: Int) { }
        func Two(s: String) { }
        func Takes(n: Int) { }
        func F(c: Bool, n: Int?, l: Long?, u: UInt8?, s: String?, any: Any?, circle: Circle?, shape: Shape?, square: Square, d: DayOfWeek?) {
        """;

    private const int Line = 9;

    /// <summary>
    /// Binds <paramref name="statement"/>, which is in line 9.
    /// </summary>
    private static void AssertErrorsIn(string statement, params string[] expected)
        => AssertErrors($"{Declarations}\n{statement} }}\nfunc Main() {{ }}", expected);

    private static BoundVariableDeclaration BindDeclaration(string declaration)
    {
        var program = AssertNoDiagnostics($"{Declarations}\n{declaration} }}\nfunc Main() {{ }}");
        var function = program.Functions.Single(static function => function.Symbol.Name == "F");
        return Assert.IsType<BoundVariableDeclaration>(Assert.Single(function.Block.Statements));
    }

    [Theory]
    [InlineData("n ?? 0", "Int")]
    [InlineData("n ?? n", "Int?")]
    [InlineData("n ?? null", "Int?")]
    [InlineData("n ?? 5L", "Long")]
    [InlineData("n ?? l", "Long?")]
    [InlineData("l ?? n", "Long?")]
    [InlineData("l ?? 0", "Long")]
    [InlineData("n ?? 1.5", "Double")]
    [InlineData("u ?? 0", "UInt8")]
    [InlineData("u ?? (c ? 1 : 2)", "UInt8")]
    [InlineData("(c ? 1 : null) ?? u", "UInt8?")]
    [InlineData("u ?? u ?? 1", "UInt8")]
    [InlineData("(u ?? u) ?? 1", "UInt8")]
    [InlineData("s ?? \"a\"", "String")]
    [InlineData("s?.Length ?? 0", "Int")]
    [InlineData("circle ?? shape", "Shape?")]
    [InlineData("shape ?? square", "Shape")]
    [InlineData("any ?? 5", "Any")]
    [InlineData("n ?? any", "Any?")]
    [InlineData("n ?? (if c { return } else { 5 })", "Int")]
    [InlineData("n ?? return", "Int")]
    [InlineData("s ?? s ?? return", "String")]
    [InlineData("u ?? (if c { return } else { return })", "UInt8")]
    [InlineData("(c ? 1 : null) ?? return", "Int")]
    public void Coalesce_UnifiesItsOperands(string expression, string type)
    {
        var declaration = BindDeclaration($"let x = {expression}");

        Assert.IsType<BoundNullCoalescingExpression>(declaration.Initializer);
        Assert.Equal(type, declaration.Variable.Type.Name);
    }

    [Theory]
    [InlineData("c ? 1 : null", "Int?")]
    [InlineData("c ? null : 1", "Int?")]
    [InlineData("c ? n : 1L", "Long?")]
    [InlineData("c ? l : 1", "Long?")]
    [InlineData("c ? square : null", "Square?")]
    [InlineData("c ? circle : shape", "Shape?")]
    [InlineData("c ? any : 1", "Any?")]
    [InlineData("c ? u : 1", "UInt8?")]
    [InlineData("c ? (c ? 1 : null) : u", "UInt8?")]
    [InlineData("c ? u : c ? null : 1", "UInt8?")]
    [InlineData("c ? (u ?? 1) : null", "UInt8?")]
    [InlineData("c ? 1 : c ? null : null", "Int?")]
    [InlineData("if c { null } else if c { 1 } else { return }", "Int?")]
    [InlineData("when { c -> \"a\"; else -> null }", "String?")]
    [InlineData("when 5 { 1 -> null; 2 -> n; else -> 2.5 }", "Double?")]
    public void ConditionalWithABranchThatMayBeNull_IsNullable(string expression, string type)
        => Assert.Equal(type, BindDeclaration($"let x = {expression}").Variable.Type.Name);

    [Theory]
    [InlineData("let x: Shape = circle ?? square")]
    [InlineData("let x: Shape? = circle ?? null")]
    [InlineData("let x: Shape = (c ? circle : null) ?? square")]
    [InlineData("let x: UInt8 = u ?? 255")]
    [InlineData("let x: UInt8 = (c ? 1 : null) ?? 2")]
    [InlineData("let x: DayOfWeek = d ?? .Monday")]
    [InlineData("let x: Bool = d == (d ?? .Monday)")]
    [InlineData("let x: Any = n ?? \"a\"")]
    [InlineData("let x: Shape = circle ?? return")]
    [InlineData("let x: Long = n ?? return")]
    [InlineData("let x: Shape? = c ? circle : c ? square : null")]
    public void ExpectedType_AppliesToBothSides(string declaration) => BindDeclaration(declaration);

    [Theory]
    [InlineData("let x = n ?? \"x\"", "SILK2034 9:11: The branches of '??' have incompatible types 'Int' and 'String'")]
    [InlineData("Print(\"${n ?? \"x\"}\")", "SILK2034 9:12: The branches of '??' have incompatible types 'Int' and 'String'")]
    [InlineData("Print(\"\" + (n ?? \"x\"))", "SILK2034 9:15: The branches of '??' have incompatible types 'Int' and 'String'")]
    [InlineData("Print(\"\" + (n ?? (c ? 1 : \"x\")))", "SILK2034 9:21: The branches of '? :' have incompatible types 'Int' and 'String'")]
    [InlineData("Two(n ?? \"x\")", "SILK2034 9:7: The branches of '??' have incompatible types 'Int' and 'String'")]
    [InlineData("let x = circle ?? square", "SILK2034 9:16: The branches of '??' have incompatible types 'Circle' and 'Square'")]
    [InlineData("let x = c ? n : \"x\"", "SILK2034 9:11: The branches of '? :' have incompatible types 'Int?' and 'String'")]
    [InlineData("let x = if c { null } else if c { 1 } else { \"x\" }", "SILK2034 9:28: The branches of 'if' have incompatible types 'Int' and 'String'")]
    [InlineData("let x = c ? 1.5 : c ? 'a' : n", "SILK2034 9:11: The branches of '? :' have incompatible types 'Double' and 'Char'")]
    [InlineData("let x: String = n ?? \"x\"", "SILK2009 9:17: Cannot convert type 'Int?' to 'String?'")]
    [InlineData("let x: Int = n ?? \"x\"", "SILK2009 9:19: Cannot convert type 'String' to 'Int'")]
    [InlineData("let x: Int = l ?? 0", "SILK2026 9:14: Cannot implicitly convert type 'Long?' to 'Int?' because the conversion could lose data; use '?.ToInt()' to convert it")]
    [InlineData("let x: Int = n ?? n", "SILK2009 9:19: Cannot convert type 'Int?' to 'Int'\n9:19: 'Int?' may be null; use '??', '!!' or check for null first")]
    [InlineData("let x: UInt8 = u ?? 300", "SILK2012 9:21: Integer literal '300' is out of range for type 'UInt8'")]
    [InlineData("Takes(s ?? 1)", "SILK2009 9:7: Cannot convert type 'String?' to 'Int?'")]
    [InlineData("let x = 1 + n ?? 2", "SILK2020 9:11: Operator '+' cannot be applied to operands of type 'Int' and 'Int?'\n9:13: 'Int?' may be null; use '??', '!!' or check for null first")]
    [InlineData("let x = n ?? U()", "SILK2016 9:14: An expression of type 'Unit' does not produce a value")]
    [InlineData("let x = U() ?? 1", "SILK2016 9:9: An expression of type 'Unit' does not produce a value")]
    [InlineData("let x = c ? null : U()", "SILK2016 9:20: An expression of type 'Unit' does not produce a value")]
    [InlineData("let x = n ?? .Monday", "SILK2183 9:14: Nothing here says which type '.Monday' is a member of; write the type before the '.'")]
    [InlineData("let x = c ? null : null", "SILK2354 9:9: The type of 'x' cannot be inferred from 'null'; add a type annotation")]
    [InlineData("let x = c ? null : return", "SILK2354 9:9: The type of 'x' cannot be inferred from 'null'; add a type annotation")]
    public void OperandsThatDoNotFit_AreOneError(string statement, string error) => AssertErrorsIn(statement, error);

    [Theory]
    [InlineData("Console.WriteLine(c ? n ?? 0 : \"a\")")]
    [InlineData("\"a\".IndexOf(c ? n : \"a\")", "SILK2034 9:15: The branches of '? :' have incompatible types 'Int?' and 'String'")]
    [InlineData("Console.ReadLine() ?? \"a\"", "SILK2089 9:9: 'Console.ReadLine' may return null, and nullable values are not yet supported by the compiler")]
    public void OperandsForDotNet_AreCheckedByWhatTheParameterTakes(string statement, params string[] errors) => AssertErrorsIn(statement, errors);

    /// <summary>
    /// The left operand gets no type from the right one, nor from an expected type.
    /// </summary>
    [Theory]
    [InlineData("null ?? 1", 1)]
    [InlineData("null ?? null", 1)]
    [InlineData("let x: Int = null ?? 1", 14)]
    [InlineData("let x: Int = (c ? null : null) ?? 1", 15)]
    [InlineData("null == null", 1)]
    [InlineData("null !== null", 1)]
    [InlineData("null?.X", 1)]
    [InlineData("null!!", 1)]
    [InlineData("let x: Int = null!!", 14)]
    [InlineData("let x: Int = (c ? null : null)!!", 15)]
    [InlineData("null ?? return", 1)]
    [InlineData("Print(null ?? \"a\")", 7)]
    public void NullOnTheLeft_HasNoType(string statement, int column)
        => AssertErrorsIn(statement, $"SILK2355 {Line}:{column}: 'null' has no type here; use it where a nullable type is expected");

    /// <summary>
    /// An operand that has an error has no other, and what an unknown function takes is not known.
    /// </summary>
    [Theory]
    [InlineData("let x = missing ?? 1", "SILK2001 9:9: The name 'missing' does not exist in the current context")]
    [InlineData("let x: String = missing ?? 1", "SILK2001 9:17: The name 'missing' does not exist in the current context")]
    [InlineData("let x = n ?? missing", "SILK2001 9:14: The name 'missing' does not exist in the current context")]
    [InlineData("let x = \"a\" ?? missing", "SILK2001 9:16: The name 'missing' does not exist in the current context")]
    [InlineData("let x = c ? null : missing", "SILK2001 9:20: The name 'missing' does not exist in the current context")]
    [InlineData("let x: Missing = n ?? \"a\"", "SILK2014 9:8: The type 'Missing' could not be found")]
    [InlineData("Missing(n ?? \"a\")", "SILK2002 9:1: The function 'Missing' does not exist")]
    [InlineData("Missing(n ?? (c ? 1 : \"a\"), c ? n : \"a\")", "SILK2002 9:1: The function 'Missing' does not exist")]
    public void EarlierError_IsTheOnlyOne(string statement, string error) => AssertErrorsIn(statement, error);

    [Theory]
    [InlineData("let x = \"a\" ?? \"b\"", "'??' on a value whose type is not nullable", 13)]
    [InlineData("let x: Int = \"a\" ?? (c ? 1 : \"b\")", "'??' on a value whose type is not nullable", 18)]
    [InlineData("let x = 5 as Int?? 0", "'??' on a value whose type is not nullable", 17)]
    [InlineData("let x: Int = (c ? 1 : 2) ?? 3", "'??' on a value whose type is not nullable", 26)]
    [InlineData("let x = (n ?? 1) ?? 2", "'??' on a value whose type is not nullable", 18)]
    [InlineData("Console.WriteLine(s ?? s)", "Giving a .NET member a value that may be null", 19)]
    [InlineData("String.IsNullOrEmpty(s ?? s)", "Giving a .NET member a value that may be null", 27)]
    // Any would take each of the branches, which have no type in common.
    [InlineData("Console.WriteLine(c ? n : \"a\")", "Giving a .NET member a value that may be null", 19)]
    [InlineData("Console.WriteLine(n ?? (c ? null : \"a\"))", "Giving a .NET member a value that may be null", 19)]
    [InlineData("Console.WriteLine(\"{0} {1}\", 1, c ? n : \"a\")", "Giving a .NET member a value that may be null", 33)]
    [InlineData("Console.WriteLine(\"{0} {1}\", n ?? \"a\", s)", "Giving a .NET member a value that may be null", 40)]
    [InlineData("String.Concat(s, c ? n : \"a\")", "Giving a .NET member a value that may be null", 15)]
    [InlineData("\"a\".Contains(s ?? (c ? \"b\" : null))", "Giving a .NET member a value that may be null", 14)]
    public void LaterPartOfNullSafety_IsNotYetSupported(string statement, string what, int column)
        => AssertErrorsIn(statement, $"SILK2015 {Line}:{column}: {what} is not yet supported by the compiler");
}
