using Silk.Compiler.Binding;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Assignments to a safe call, <c>a?.B = v</c> and <c>a?[i] = v</c> (rule 6.9.3.1): what they accept, and their errors.
/// </summary>
public sealed class BinderSafeAssignmentTests
{
    private const string Declarations = """
        struct P(var X: Int, var In: Q) { mutating func Set() { X = 1 } }; struct Q(var Y: Int)
        open class A(var Count: Int, var Text: String, var Maybe: String?, var Item: P?, var Next: A?, let Fixed: Int) {
            var Wide: Long = 0; var Small: UInt8 = 0; var Shape: Any = 0; var Closed: Int = 0
                private set
            var Computed: Int get() = 1
            func Get(): Int = 1
        }
        class B() : A(1, "", null, null, null, 1)
        func F(a: A?, b: B?, p: P?, n: Int?, s: String?, chars: System.Text.StringBuilder?) {
        """;

    /// <summary>
    /// Binds <paramref name="statement"/>, which is in line 10.
    /// </summary>
    private static void AssertErrorsIn(string statement, params string[] expected)
        => AssertErrors($"{Declarations}\n{statement} }}\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("a?.Count = 1")]
    [InlineData("a?.Next?.Count = 1")]
    [InlineData("(a?.Next)?.Count = 1")]
    [InlineData("a!!.Next?.Count = 1")]
    [InlineData("b?.Count = 1")]
    [InlineData("a?.Maybe = s")]
    [InlineData("a?.Maybe = null")]
    [InlineData("a?.Item = null")]
    [InlineData("a?.Item = P(1, Q(1))")]
    [InlineData("a?.Item = p")]
    [InlineData("a?.Next = b")]
    [InlineData("a?.Shape = 1")]
    // The value sees the type of the member.
    [InlineData("a?.Wide = 5")]
    [InlineData("a?.Wide = true ? 5 : 6L")]
    [InlineData("a?.Small = 200")]
    [InlineData("a?.Count = n ?? 0")]
    [InlineData("a?.Wide += 5")]
    [InlineData("a?.Text += 5")]
    [InlineData("chars?[0] = 'x'")]
    [InlineData("s?.ToCharArray()?[n ?? 0] = 'x'")]
    [InlineData("if true { a?.Count = 1 } else { a?.Count -= 1 }")]
    [InlineData("when { true -> a?.Count = 1; else -> a?.Count *= 2 }")]
    public void SafeCall_CanBeAssigned(string statement) => AssertErrorsIn(statement);

    [Fact]
    public void SafeAssignment_IsASafeCallWithoutAValue()
    {
        var program = AssertNoDiagnostics($"{Declarations}\na?.Next?.Count = 1 }}\nfunc Main() {{ }}");
        var function = program.Functions.Single(static function => function.Symbol.Name == "F");

        var assignment = Assert.IsType<BoundSafeCallExpression>(Assert.IsType<BoundExpressionStatement>(Assert.Single(function.Block.Statements)).Expression);
        Assert.Equal("Unit", assignment.Type.Name);
        Assert.IsType<BoundSafeCallExpression>(assignment.Receiver);
    }

    // The errors are those of an assignment with '.' (rule 6.9.2), and nothing follows from them.
    [Theory]
    [InlineData("a?.Count = n", "SILK2009 10:12: Cannot convert type 'Int?' to 'Int'\n10:12: 'Int?' may be null; use '??', '!!' or check for null first")]
    [InlineData("a?.Count = null", "SILK2353 10:12: 'null' cannot be converted to 'Int'; only a nullable type can hold it")]
    [InlineData("a?.Small = 300", "SILK2012 10:12: Integer literal '300' is out of range for type 'UInt8'")]
    [InlineData("a?.Count += 1.5", "SILK2026 10:1: Cannot implicitly convert type 'Double' to 'Int' because the conversion could lose data; convert the result explicitly")]
    [InlineData("a?.Fixed = 1", "SILK2022 10:4: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("a?.Closed = 1", "SILK2085 10:4: Cannot assign to 'A.Closed' because its setter is private")]
    [InlineData("a?.Computed = 1", "SILK2085 10:4: Cannot assign to 'A.Computed' because it has no setter")]
    [InlineData("a?.Get = 1", "SILK2024 10:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("a?.Get() = 1", "SILK2024 10:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("a?.Missing = 1", "SILK2065 10:4: The type 'A' has no member named 'Missing'")]
    [InlineData("a?.Next.Count = 1", "SILK2351 10:9: Cannot use 'Count' on a value of type 'A?' because it may be null; use '?.', '!!' or copy it into a 'let' local and check the copy")]
    [InlineData("a?[0] = 1", "SILK2090 10:2: A value of type 'A' cannot be indexed")]
    [InlineData("s?[0] = 'a'", "SILK2085 10:2: Cannot assign to 'String.subscript' because it has no setter")]
    [InlineData("missing?.Count = 1", "SILK2001 10:1: The name 'missing' does not exist in the current context")]
    [InlineData("missing?[0] += 1", "SILK2001 10:1: The name 'missing' does not exist in the current context")]
    [InlineData("a?.Count = missing", "SILK2001 10:12: The name 'missing' does not exist in the current context")]
    public void Misuse_IsOneError(string statement, string error) => AssertErrorsIn(statement, error);

    /// <summary>
    /// Nothing before a <c>++</c> can be a safe call, except before a <c>!!</c>.
    /// </summary>
    [Fact]
    public void IncrementOfAMemberOfANullable_DoesNotAdviseASafeCall()
        => AssertErrors(
            "class C { var N: Int = 0; func D(): C = self; func At(i: Int): C? = self }\nfunc F(c: C, d: C?) {\nc.At(c.N++).N++\nd.D().N++\nd.At(1)!!.N++ }\nfunc Main() { }",
            "SILK2351 3:13: Cannot use 'N' on a value of type 'C?' because it may be null; use '!!' or copy it into a 'let' local and check the copy",
            "SILK2351 4:3: Cannot use 'D' on a value of type 'C?' because it may be null; use '!!' or check for null first",
            "SILK2351 5:3: Cannot use 'At' on a value of type 'C?' because it may be null; use '?.', '!!' or check for null first");

    [Theory]
    [InlineData("a?.Count++", 9, "++", "a?.Count += 1")]
    [InlineData("--a?.Count", 1, "--", "a?.Count -= 1")]
    [InlineData("a?.Next?.Wide--", 14, "--", "a?.Next?.Wide -= 1")]
    [InlineData("a /* why */ ?. Count++", 21, "++", "a?.Count += 1")]
    [InlineData("++a?.Next // why\n ?.Count", 1, "++", "a?.Next?.Count += 1")]
    [InlineData("(a // why\n ?? a)?.Count++", 14, "++", "(a ?? a)?.Count += 1", 11)]
    public void IncrementOfASafeCall_NamesTheAssignment(string statement, int column, string @operator, string replacement, int line = 10)
        => AssertErrorsIn(statement, $"SILK2359 {line}:{column}: '{@operator}' cannot be applied to a safe call; write '{replacement}'");

    // The assignment would be the same error.
    [Theory]
    [InlineData("a?.Text++", "SILK2021 10:8: Operator '++' cannot be applied to an operand of type 'String'")]
    [InlineData("a?.Fixed++", "SILK2022 10:4: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("missing?.Count++", "SILK2001 10:1: The name 'missing' does not exist in the current context")]
    public void IncrementOfASafeCall_ThatCouldNotBeAssigned_GivesThatError(string statement, string error) => AssertErrorsIn(statement, error);

    [Theory]
    [InlineData("p?.X = 1", "p", "P?", false, true)]
    [InlineData("p?.X += 1", "p", "P?", false, true)]
    [InlineData("p?.X++", "p", "P?", false, true)]
    [InlineData("p?.Set()", "p", "P?", false, true)]
    [InlineData("a?.Item?.X = 1", "a?.Item", "P?", true)]
    [InlineData("a?.Item?.Set()", "a?.Item", "P?", true)]
    [InlineData("a\n  ?.Next // why\n  ?.Item?.X = 1", "a?.Next?.Item", "P?", true)]
    [InlineData("p?.In?.Y = 1", "p", "P?", false, true)]
    public void StructInANullable_CannotBeChangedInPlace(string statement, string value, string type, bool isAssignedBack, bool isChecked = false)
        => AssertErrorsIn(
            statement,
            $"SILK2360 10:1: Cannot change '{value}' in place because its type '{type}' is nullable; copy its value to a 'var' with '!!'"
                + (isAssignedBack ? ", change the copy and assign it back" : isChecked ? " or after a null check, and change the copy" : ", and change the copy"));
}
