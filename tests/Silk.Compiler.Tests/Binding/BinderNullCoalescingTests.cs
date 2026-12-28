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
        func TakesText(s: String) { }
        func OfShapes(shape: Shape) { }
        func OfShapes(n: Int) { }
        func F(c: Bool, n: Int?, l: Long?, u: UInt8?, s: String?, any: Any?, circle: Circle?, shape: Shape?, square: Square, d: DayOfWeek?, comparable: IComparable?) {
        """;

    private const int Line = 12;

    /// <summary>
    /// Binds <paramref name="statement"/>, which is in line 12.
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
    [InlineData("Print(\"\" + (n ?? (c ? 1 : \"x\")))", "SILK2034 12:21: The branches of '? :' have incompatible types 'Int' and 'String'")]
    [InlineData("let x = circle ?? square", "SILK2034 12:16: The branches of '??' have incompatible types 'Circle' and 'Square'")]
    [InlineData("let x = c ? n : \"x\"", "SILK2034 12:11: The branches of '? :' have incompatible types 'Int?' and 'String'")]
    [InlineData("let x = if c { null } else if c { 1 } else { \"x\" }", "SILK2034 12:28: The branches of 'if' have incompatible types 'Int' and 'String'")]
    [InlineData("let x = c ? 1.5 : c ? 'a' : n", "SILK2034 12:11: The branches of '? :' have incompatible types 'Double' and 'Char'")]
    [InlineData("let x = c ? (n ?? \"x\") : 5", "SILK2034 12:11: The branches of '? :' have incompatible types 'String' and 'Int'")]
    [InlineData("let x = c ? 5 : (s ?? n)", "SILK2034 12:11: The branches of '? :' have incompatible types 'Int' and 'String?'")]
    [InlineData("let x = c ? (any ?? \"x\") : 5", "SILK2034 12:11: The branches of '? :' have incompatible types 'String' and 'Int'")]
    [InlineData("let x = n ?? true", "SILK2034 12:11: The branches of '??' have incompatible types 'Int' and 'Bool'")]
    [InlineData("let x: String = n ?? 5", "SILK2009 12:17: Cannot convert type 'Int?' to 'String?'", "SILK2009 12:22: Cannot convert type 'Int' to 'String'\n12:22: use a template to convert it, as in '\"${5}\"'")]
    [InlineData("let x: String = n ?? l ?? 5", "SILK2009 12:17: Cannot convert type 'Int?' to 'String?'", "SILK2009 12:22: Cannot convert type 'Long?' to 'String?'", "SILK2009 12:27: Cannot convert type 'Int' to 'String'\n12:27: use a template to convert it, as in '\"${5}\"'")]
    [InlineData("let x: String = n ?? (c ? 1 : \"x\")", "SILK2009 12:27: Cannot convert type 'Int' to 'String'\n12:27: use a template to convert it, as in '\"${1}\"'")]
    [InlineData("let x: String = n ?? when { c -> 1; else -> \"x\" }", "SILK2009 12:34: Cannot convert type 'Int' to 'String'\n12:34: use a template to convert it, as in '\"${1}\"'")]
    [InlineData("let x: String = n ?? l ?? (c ? 1 : \"x\")", "SILK2009 12:32: Cannot convert type 'Int' to 'String'\n12:32: use a template to convert it, as in '\"${1}\"'")]
    [InlineData("let x: String = (c ? n : \"x\") ?? 5", "SILK2009 12:22: Cannot convert type 'Int?' to 'String?'")]
    [InlineData("TakesText(n ?? (c ? 1 : \"x\"))", "SILK2009 12:21: Cannot convert type 'Int' to 'String'\n12:21: use a template to convert it, as in '\"${1}\"'")]
    [InlineData("let x: String = n ?? return", "SILK2009 12:17: Cannot convert type 'Int?' to 'String?'")]
    [InlineData("let x: String = n ?? s", "SILK2009 12:22: Cannot convert type 'String?' to 'String'\n12:22: 'String?' may be null; use '??', '!!' or check for null first")]
    [InlineData("let x: String = s ?? n", "SILK2009 12:22: Cannot convert type 'Int?' to 'String'\n12:22: 'Int?' may be null; use '??', '!!' or check for null first")]
    [InlineData("let x: String = s ?? s ?? n", "SILK2009 12:27: Cannot convert type 'Int?' to 'String'\n12:27: 'Int?' may be null; use '??', '!!' or check for null first")]
    [InlineData("let x: Double = n ?? \"x\"", "SILK2009 12:22: Cannot convert type 'String' to 'Double'")]
    [InlineData("OfShapes(n ?? \"x\")", "SILK2055 12:1: No overload of 'OfShapes' accepts these arguments\n9:6: Candidate: OfShapes(shape: Shape)\n10:6: Candidate: OfShapes(n: Int)")]
    [InlineData("let x: Int = n ?? \"x\"", "SILK2009 12:19: Cannot convert type 'String' to 'Int'")]
    [InlineData("let x: Int = l ?? 0", "SILK2026 12:14: Cannot implicitly convert type 'Long?' to 'Int?' because the conversion could lose data; use '?.ToInt()' to convert it")]
    [InlineData("let x: Int = n ?? n", "SILK2009 12:19: Cannot convert type 'Int?' to 'Int'\n12:19: 'Int?' may be null; use '??', '!!' or check for null first")]
    [InlineData("let x: UInt8 = u ?? 300", "SILK2012 12:21: Integer literal '300' is out of range for type 'UInt8'")]
    [InlineData("Takes(s ?? 1)", "SILK2009 12:7: Cannot convert type 'String?' to 'Int?'")]
    [InlineData("let x = 1 + n ?? 2", "SILK2020 12:11: Operator '+' cannot be applied to operands of type 'Int' and 'Int?'\n12:13: 'Int?' may be null; use '(n ?? 0)', 'n!!' or check for null first")]
    [InlineData("let x = n ?? U()", "SILK2016 12:14: An expression of type 'Unit' does not produce a value")]
    [InlineData("let x = U() ?? 1", "SILK2016 12:9: An expression of type 'Unit' does not produce a value")]
    [InlineData("let x = c ? null : U()", "SILK2016 12:20: An expression of type 'Unit' does not produce a value")]
    [InlineData("let x = n ?? .Monday", "SILK2183 12:14: Nothing here says which type '.Monday' is a member of; write the type before the '.'")]
    [InlineData("let x = c ? null : null", "SILK2354 12:9: The type of 'x' cannot be inferred from 'null'; add a type annotation")]
    [InlineData("let x = c ? null : return", "SILK2354 12:9: The type of 'x' cannot be inferred from 'null'; add a type annotation")]
    public void OperandsThatDoNotFit_AreReported(string statement, params string[] errors) => AssertErrorsIn(statement, errors);

    /// <summary>
    /// A <c>??</c> beside a bound applies to the whole range (rule 5.5.7.1), so the error shows where the parentheses go. A range in
    /// parentheses is meant as it is written, and so are two ranges.
    /// </summary>
    [Theory]
    [InlineData("for i in 0...n ?? 0 { }", "SILK2365 12:16: '??' applies to the whole range '0...n'; write '0...(n ?? 0)'")]
    [InlineData("for i: Int in (0..<n ?? n ?? 5) { missing }", "SILK2365 12:22: '??' applies to the whole range '0..<n'; write '0..<(n ?? n ?? 5)'")]
    [InlineData("for i in 0...\n n // a bound\n ?? 0 { }", "SILK2365 14:2: '??' applies to the whole range '0...n'; write '0...(n ?? 0)'")]
    [InlineData("for i in n ?? 0...5 { }", "SILK2366 12:12: '??' takes the whole range '0...5' as its right side; write '(n ?? 0)...5'")]
    [InlineData("for i in n ?? n ?? 1..<5 { }", "SILK2366 12:17: '??' takes the whole range '1..<5' as its right side; write '(n ?? n ?? 1)..<5'")]
    [InlineData("for i in n ?? 0...n ?? 5 { }", "SILK2365 12:21: '??' applies to the whole range '0...n'; write '(n ?? 0)...(n ?? 5)'")]
    [InlineData("when 1 { in 0...n ?? 9 -> { }; else -> { } }", "SILK2365 12:19: '??' applies to the whole range '0...n'; write '0...(n ?? 9)'")]
    [InlineData("when 1 { !in n ?? 0...9 -> { }; else -> { } }", "SILK2366 12:16: '??' takes the whole range '0...9' as its right side; write '(n ?? 0)...9'")]
    [InlineData("for i in (0...n) ?? 0 { }", "SILK2015 12:10: A 'for' loop over anything but a range is not yet supported by the compiler")]
    [InlineData("for i in n ?? (0...5) { }", "SILK2015 12:10: A 'for' loop over anything but a range is not yet supported by the compiler")]
    [InlineData("for i in 0...n ?? 0...5 { }", "SILK2015 12:10: A 'for' loop over anything but a range is not yet supported by the compiler")]
    [InlineData("for i in n ?? 0 { }", "SILK2015 12:10: A 'for' loop over anything but a range is not yet supported by the compiler")]
    [InlineData("when 1 { in (0...n) ?? 9 -> { }; else -> { } }", "SILK2015 12:13: An 'in' condition over anything but a range is not yet supported by the compiler")]
    [InlineData("let r = 0...n ?? 0", "SILK2015 12:9: A range used as a value is not yet supported by the compiler")]
    public void CoalescingBesideARange_NeedsParentheses(string statement, string error) => AssertErrorsIn(statement, error);

    [Theory]
    [InlineData("Console.WriteLine(c ? n ?? 0 : \"a\")")]
    [InlineData("\"a\".IndexOf(c ? n : \"a\")", "SILK2034 12:15: The branches of '? :' have incompatible types 'Int?' and 'String'")]
    [InlineData("let a: String = Console.ReadLine() ?? \"a\"")]
    [InlineData("Console.WriteLine(s ?? s)")]
    [InlineData("String.IsNullOrEmpty(s ?? s)")]
    // Any? takes each of the branches, which have no type in common.
    [InlineData("Console.WriteLine(c ? n : \"a\")")]
    [InlineData("Console.WriteLine(n ?? (c ? null : \"a\"))")]
    [InlineData("Console.WriteLine(\"{0} {1}\", 1, c ? n : \"a\")")]
    [InlineData("Console.WriteLine(\"{0} {1}\", n ?? \"a\", s)")]
    [InlineData("String.Concat(s, c ? n : \"a\")")]
    public void OperandsForDotNet_AreCheckedByWhatTheParameterTakes(string statement, params string[] errors) => AssertErrorsIn(statement, errors);

    /// <summary>
    /// Where one operand is a <c>String</c>, the other becomes text, whatever its type is (rule 7.6.1).
    /// </summary>
    [Theory]
    [InlineData("n ?? \"x\"", "String")]
    [InlineData("s ?? 5", "String")]
    [InlineData("s ?? n", "String?")]
    [InlineData("n ?? s", "String?")]
    [InlineData("n ?? l ?? \"x\"", "String")]
    [InlineData("n ?? s ?? \"x\"", "String")]
    [InlineData("(n ?? s) ?? 5", "String")]
    [InlineData("circle ?? \"x\"", "String")]
    [InlineData("(c ? 1 : null) ?? \"x\"", "String")]
    [InlineData("n ?? (c ? \"x\" : null)", "String?")]
    [InlineData("s ?? (c ? 1 : null)", "String?")]
    [InlineData("s ?? (if c { return } else { 5 })", "String")]
    [InlineData("n ?? (if c { return } else { \"x\" })", "String")]
    [InlineData("any ?? \"x\"", "String")]
    [InlineData("s ?? any", "String?")]
    [InlineData("comparable ?? \"x\"", "String")]
    [InlineData("s ?? comparable", "String?")]
    [InlineData("any ?? n ?? \"x\"", "String")]
    [InlineData("c ? (any ?? \"x\") : any", "Any?")]
    [InlineData("s ?? return", "String")]
    [InlineData("s ?? null", "String?")]
    public void OperandBesideAString_BecomesText(string expression, string type)
        => Assert.Equal(type, BindDeclaration($"let x = {expression}").Variable.Type.Name);

    [Theory]
    [InlineData("let x: String = n ?? \"x\"")]
    [InlineData("let x: String = any ?? \"x\"")]
    [InlineData("let x: String? = s ?? comparable")]
    [InlineData("let x: String = s ?? 5")]
    [InlineData("let x: String? = s ?? n")]
    [InlineData("let x: String = n ?? l ?? \"x\"")]
    [InlineData("let x: String = (c ? 1 : null) ?? \"x\"")]
    [InlineData("let x: String = s ?? (c ? 1 : 2)")]
    [InlineData("let x: String = s ?? (n ?? 2)")]
    [InlineData("let x: String = c ? (n ?? \"x\") : \"y\"")]
    [InlineData("let x: String = n ?? .Empty")]
    [InlineData("let x: String? = s ?? (c ? null : null)")]
    [InlineData("let x: Any = c ? (n ?? \"x\") : 5")]
    [InlineData("Two(n ?? \"x\")")]
    [InlineData("TakesText(n ?? \"x\")")]
    public void ExpectedString_AllowsText(string statement) => AssertErrorsIn(statement);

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
    [InlineData("let x = missing ?? 1", "SILK2001 12:9: The name 'missing' does not exist in the current context")]
    [InlineData("let x: String = missing ?? 1", "SILK2001 12:17: The name 'missing' does not exist in the current context")]
    [InlineData("let x = n ?? missing", "SILK2001 12:14: The name 'missing' does not exist in the current context")]
    [InlineData("let x = \"a\" ?? missing", "SILK2001 12:16: The name 'missing' does not exist in the current context")]
    [InlineData("let x = c ? null : missing", "SILK2001 12:20: The name 'missing' does not exist in the current context")]
    [InlineData("let x: Missing = n ?? \"a\"", "SILK2014 12:8: The type 'Missing' could not be found")]
    [InlineData("Missing(n ?? \"a\")", "SILK2002 12:1: The function 'Missing' does not exist")]
    [InlineData("Missing(n ?? (c ? 1 : \"a\"), c ? n : \"a\")", "SILK2002 12:1: The function 'Missing' does not exist")]
    public void EarlierError_IsTheOnlyOne(string statement, string error) => AssertErrorsIn(statement, error);
}
