using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Uses of a member or element of a value that may be null: where the use would be an error on any value because of the
/// member itself, that is the error, and otherwise it is that the value may be null.
/// </summary>
public sealed class BinderUnusableMemberTests
{
    private const string Declarations = """
        interface IShow { func Show(): Int }
        open class Base { class Part { } }
        class Order(let Id: Int, var Title: String, private let Secret: Int, let Next: Order?) : Base(), IShow {
            class Line { }
            var Total: Int = 0 private set
            private func Hide(n: Int): Int = n
            private func Mix(n: Int): Int = n
            func Mix(s: String): Int = 1
            override func IShow.Show(): Int = 1
        }
        struct Spot(let X: Int, private let Y: Int)
        """;

    private static void AssertErrorIn(string type, string statement, string error)
        => AssertErrors($"{Declarations}\nfunc F(o: {type}) {{\n{statement}\n}}\nfunc Main() {{ }}", error);

    private static string Static(int column, string type, string member) => $"SILK2072 13:{column}: '{type}.{member}' is static; use it through the type '{type}'";

    private static string Private(int column, string member) => $"SILK2066 13:{column}: '{member}' is private and cannot be used here";

    /// <summary>
    /// The error is the same as on a value that is not null, also where the use has more parts.
    /// </summary>
    [Theory]
    [InlineData("Order", "o.Line()", 3, "Line")]
    [InlineData("Order", "o.Line", 3, "Line")]
    [InlineData("Order", "o.Line = 3", 3, "Line")]
    [InlineData("Order", "o.Line().Size", 3, "Line")]
    [InlineData("Order", "o.Part()", 3, "Part")]
    [InlineData("String", "o.Concat(\"a\", \"b\")", 3, "Concat")]
    [InlineData("Int", "Print(o.MaxValue)", 9, "MaxValue")]
    public void StaticMemberOrNestedType_IsTheError(string type, string statement, int column, string member)
        => AssertSameError(type, statement, Static(column, type, member));

    [Theory]
    [InlineData("Order", "o.Secret", 3, "Secret")]
    [InlineData("Order", "o.Secret.Size", 3, "Secret")]
    [InlineData("Order", "Int.TryParse(\"1\", &o.Secret)", 22, "Secret")]
    [InlineData("Order", "o.Hide(1)", 3, "Hide")]
    [InlineData("Order", "o.Hide(wrong)", 3, "Hide")]
    [InlineData("Spot", "o.Y", 3, "Y")]
    [InlineData("Spot", "o.Y = 1", 3, "Y")]
    public void MemberThatIsNotAccessible_IsTheError(string type, string statement, int column, string member)
        => AssertSameError(type, statement, Private(column, member));

    [Theory]
    [InlineData("Order", "o.Total = 1", "SILK2085 13:3: Cannot assign to 'Order.Total' because its setter is private")]
    [InlineData("Order", "o.Total += 1", "SILK2085 13:3: Cannot assign to 'Order.Total' because its setter is private")]
    [InlineData("Order", "o.Id = 1", "SILK2022 13:3: Cannot assign to 'Id' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("Spot", "o.X = 1", "SILK2022 13:3: Cannot assign to 'X' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("String", "o.Length = 1", "SILK2085 13:3: Cannot assign to 'String.Length' because it has no setter")]
    [InlineData("String", "o[0] = 'a'", "SILK2085 13:2: Cannot assign to 'String.subscript' because it has no setter")]
    public void MemberThatCannotBeAssigned_IsTheError(string type, string statement, string error) => AssertSameError(type, statement, error);

    [Theory]
    [InlineData("Order", "o.Mix", "SILK2084 13:3: 'Order.Mix' is a method and must be called")]
    [InlineData("Order", "Int.TryParse(\"1\", &o.Mix)", "SILK2084 13:22: 'Order.Mix' is a method and must be called")]
    [InlineData("HashCode", "o.GetHashCode()", "SILK2077 13:3: 'GetHashCode' is obsolete: HashCode is a mutable struct and should not be compared with other HashCodes. Use ToHashCode to retrieve the computed hash code.")]
    [InlineData("Order", "o.Id()", "SILK2058 13:3: 'Id' is a property of type 'Int' and cannot be called")]
    [InlineData("Order", "o[0]", "SILK2090 13:2: A value of type 'Order' cannot be indexed")]
    [InlineData("System.AppDomain", "o.AssemblyLoad", "SILK2068 13:3: 'AppDomain.AssemblyLoad' needs events, which is not yet supported by the compiler")]
    [InlineData("String", "o.Split<Int>(1)", "SILK2015 13:3: A generic method is not yet supported by the compiler")]
    public void MemberThatCannotBeUsedLikeThis_IsTheError(string type, string statement, string error) => AssertSameError(type, statement, error);

    /// <summary>
    /// The cast that the error suggests is one for a value that may be null.
    /// </summary>
    [Fact]
    public void MemberOfAnInterfaceOnly_IsTheErrorWithANullableCast()
        => AssertErrorIn("Order?", "o.Show()",
            "SILK2315 13:3: 'Order' implements 'IShow.Show' only for 'IShow'; convert it to 'IShow?' first\n9:25: 'Order.IShow.Show' is declared here");

    /// <summary>
    /// The arguments do not decide whether a member can be used, and neither does what is used of the member.
    /// </summary>
    [Theory]
    [InlineData("Order", "o.Title = \"a\"", 3, "Title")]
    [InlineData("Order", "o.Total", 3, "Total")]
    [InlineData("Order", "o.Mix(1)", 3, "Mix")]
    [InlineData("Order", "o.Mix(wrong)", 3, "Mix")]
    [InlineData("Order", "o.Mix(\"a\", 1)", 3, "Mix")]
    [InlineData("Order", "o.Next.Line()", 3, "Next")]
    [InlineData("Order", "o.Next.Secret = 3", 3, "Next")]
    [InlineData("Order", "o?.Next.Title = \"a\"", 9, "Title", "copy it into a 'let' local and check the copy")]
    [InlineData("String", "o.Equals(1, 2, 3)", 3, "Equals")]
    public void MemberThatCanBeUsed_SaysThatTheValueMayBeNull(string type, string statement, int column, string member, string check = "check for null first")
        => AssertErrorIn($"{type}?", statement, $"SILK2351 13:{column}: Cannot use '{member}' on a value of type '{type}?' because it may be null; use '?.', '!!' or {check}");

    private static void AssertSameError(string type, string statement, string error)
    {
        AssertErrorIn($"{type}?", statement, error);
        AssertErrorIn(type, statement, error);
    }
}
