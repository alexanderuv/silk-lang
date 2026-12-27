using Silk.Compiler.Binding;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The type of <c>a!!</c> (rule 7.8), what <c>Print</c> takes from a <c>??</c> (rule 3.12.3), and the errors of <c>!!</c> and of
/// a jump on the right of <c>??</c>.
/// </summary>
public sealed class BinderNotNullTests
{
    private const string Declarations = """
        struct C(var N: Int, var Inner: D) { mutating func Up() { N += 1 } }
        struct D(var M: Int)
        class K(var Item: C?, let Fixed: C?)
        func U() { }
        func F(c: Bool, n: Int?, s: String?, any: Any?, item: C?, k: K?) {
        """;

    /// <summary>
    /// Binds <paramref name="statement"/>, which is in line 6.
    /// </summary>
    private static void AssertErrorsIn(string statement, params string[] expected)
        => AssertErrors($"{Declarations}\n{statement} }}\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("n!!", "Int")]
    [InlineData("s!!", "String")]
    [InlineData("any!!", "Any")]
    [InlineData("item!!", "C")]
    [InlineData("k!!.Item", "C?")]
    [InlineData("k?.Item!!", "C")]
    [InlineData("(c ? 1 : null)!!", "Int")]
    [InlineData("(n ?? n)!!", "Int")]
    public void NotNull_HasTheTypeWithoutTheQuestionMark(string expression, string type)
    {
        var program = AssertNoDiagnostics($"{Declarations}\nlet x = {expression} }}\nfunc Main() {{ }}");
        var function = program.Functions.Single(static function => function.Symbol.Name == "F");

        Assert.Equal(type, Assert.IsType<BoundVariableDeclaration>(Assert.Single(function.Block.Statements)).Variable.Type.Name);
    }

    [Theory]
    [InlineData("U()!!", "SILK2016 6:1: An expression of type 'Unit' does not produce a value")]
    [InlineData("missing!!", "SILK2001 6:1: The name 'missing' does not exist in the current context")]
    [InlineData("let x: String = n!!", "SILK2009 6:17: Cannot convert type 'Int' to 'String'")]
    [InlineData("k!!.Item.N", "SILK2351 6:10: Cannot use 'N' on a value of type 'C?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("k!!.Fixed = null", "SILK2022 6:5: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("item!! = C(1, D(1))", "SILK2024 6:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("n!! += 1", "SILK2024 6:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("n ?? n = 1", "SILK2024 6:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("s != null || return", "SILK2016 6:14: An expression of type 'Nothing' does not produce a value")]
    [InlineData("n ?? break", "SILK2039 6:6: 'break' can only be used inside a loop")]
    [InlineData("while c { n ?? break@no }", "SILK2040 6:22: There is no enclosing loop labeled 'no'")]
    [InlineData("n ?? return 1", "SILK2009 6:13: Cannot convert type 'Int' to 'Unit'")]
    public void Misuse_IsOneError(string statement, string error) => AssertErrorsIn(statement, error);

    /// <summary>
    /// A struct in a nullable value is in no place that it may change in (rule 4.4).
    /// </summary>
    [Theory]
    [InlineData("item!!.Up()", 1, "item")]
    [InlineData("item!!.N = 1", 1, "item")]
    [InlineData("item!!.N++", 1, "item")]
    [InlineData("k!!.Item!!.N += 1", 1, "k!!.Item")]
    [InlineData("k?.Item!!.N = 1", 1, "k?.Item")]
    [InlineData("((item))!!.N = 1", 3, "item")]
    [InlineData("item!!.Inner.M = 5", 1, "item")]
    [InlineData("item!!.Inner.M++", 1, "item")]
    [InlineData("(item as C?)!!.N = 1", 2, "item as C?")]
    public void StructInANullable_CannotBeChangedInPlace(string statement, int column, string value)
        => AssertErrorsIn(
            statement,
            $"SILK2360 6:{column}: Cannot change '{value}' in place because its type 'C?' is nullable; copy it to a 'var', change the copy and assign it back");

    /// <summary>
    /// A cast to a type without <c>?</c> throws for null as <c>!!</c> does, but its value is a copy, as that of any cast.
    /// </summary>
    [Theory]
    [InlineData("(item as C).N = 3", "SILK2087 6:13: Cannot change 'N' because it belongs to a temporary copy")]
    [InlineData("(any as C).N += 3", "SILK2087 6:12: Cannot change 'N' because it belongs to a temporary copy")]
    [InlineData("(item as C).Up()", "SILK2105 6:13: Cannot call 'mutating' method 'C.Up' because it belongs to a temporary copy")]
    public void CastOfANullableStruct_IsATemporaryCopy(string statement, string error) => AssertErrorsIn(statement, error);

    /// <summary>
    /// A function without a return type cannot have a <c>return</c> in its expression body (rule 3.11.2).
    /// </summary>
    [Fact]
    public void ReturnForNull_NeedsAReturnType()
    {
        AssertNoDiagnostics("func F(n: Int?): Int = n ?? return 1\nfunc Main() { }");
        AssertErrors(
            "func F(n: Int?) = n ?? return 1\nfunc Main() { }",
            "SILK2028 1:24: The return type of 'F' cannot be inferred because its body depends on it; add a return type annotation");
    }

    [Theory]
    [InlineData("Print(n ?? \"x\")")]
    [InlineData("Print(n ?? (c ? 1 : \"x\"))")]
    [InlineData("Print(c ? n ?? \"x\" : 1)")]
    [InlineData("Print((c ? n : \"x\") ?? 1.5)")]
    [InlineData("Print(n ?? s ?? 1.5)")]
    [InlineData("Print(n ?? return)")]
    public void Print_NeedsNoCommonType(string statement) => AssertErrorsIn(statement);

    [Theory]
    [InlineData("s!!!!", "'!!' on a value whose type is not nullable", 4)]
    [InlineData("5!!", "'!!' on a value whose type is not nullable", 2)]
    [InlineData("n!! ?? 1", "'??' on a value whose type is not nullable", 5)]
    public void LaterPartOfNullSafety_IsNotYetSupported(string statement, string what, int column)
        => AssertErrorsIn(statement, $"SILK2015 6:{column}: {what} is not yet supported by the compiler");
}
