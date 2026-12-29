using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Uses of a member on a value whose type has an error in its header. A supertype that is not known may have a member of the
/// name, whatever a known one has, so what the name means is not known and nothing is reported about its uses. The uses of a name
/// alone are in <see cref="UnknownSupertypeNameTests"/>.
/// </summary>
public sealed class UnknownSupertypeValueTests
{
    private const string Declarations = """
        struct Point { var X: Int = 0; let Fixed: Spot = Spot(); func Next(): Spot = Spot(); mutating func Move() { X = 1 } }; struct Spot { var X: Int = 0 }
        interface Known : System.Collections.IEnumerator { let Size: Int; let At: Point; var Place: Point; func Get(): Int }
        interface Left { let G: Int }; interface Right { let G: String }
        """;

    [Fact]
    public void MemberThatAnUnknownInterfaceMayHave_IsNotReported()
        => AssertDiagnostics(
            """
            interface Known { let Size: Int; func Get(): Int }
            class C : Missing, Known { func F() { self.Size = 1; self.Get } }
            func Use(c: C) { c.Size = 1; c.Get }
            func Main() { }
            """,
            "SILK2014 2:11: The type 'Missing' could not be found");

    [Theory]
    [InlineData("v.Size = 1")]
    [InlineData("v.Size += 1")]
    [InlineData("v.Size++")]
    [InlineData("(v).Size = 1")]
    [InlineData("v.Get")]
    [InlineData("v.Get = 1")]
    [InlineData("v.Get.Other")]
    [InlineData("v.Get.Other()")]
    [InlineData("let n = v.Get + 1")]
    [InlineData("Print(\"${v.Get}\")")]
    [InlineData("v.Current = 1")]
    [InlineData("Print(v.Current)")]
    [InlineData("v.At.X = 1")]
    [InlineData("v.At.X++")]
    [InlineData("v.At.Fixed.X = 1")]
    [InlineData("v.At.Move()")]
    [InlineData("Int.TryParse(\"1\", &v.Size)")]
    [InlineData("Int.TryParse(\"1\", &v.Get)")]
    [InlineData("v.Size.Other")]
    [InlineData("v.At.Other = 1")]
    [InlineData("v.Place.Fixed.X = 1")]
    [InlineData("v.Place.Next().X = 1")]
    [InlineData("v.At.Next().X = 1")]
    [InlineData("Int.TryParse(\"1\", &v.At.X)")]
    public void MemberThatAnUnknownSupertypeMayHave_IsNotReported(string statement)
        => AssertDiagnostics(
            $$"""
            {{Declarations}}
            class C : Missing, Known { func F() { {{OnSelf(statement)}} } }
            struct S : Missing, Known { func F() { {{OnSelf(statement)}} } }
            interface I : Missing, Known { func F() { {{OnSelf(statement)}} } }
            open class B : Missing, Known
            class D : B() { func F() { {{OnSelf(statement)}} } }
            func OfClass(v: C) { {{statement}} }
            func OfStruct(v: S) { {{statement}} }
            func OfInterface(v: I) { {{statement}} }
            func OfSubclass(v: D) { {{statement}} }
            func Main() { }
            """,
            "SILK2014 4:11: The type 'Missing' could not be found",
            "SILK2014 5:12: The type 'Missing' could not be found",
            "SILK2014 6:15: The type 'Missing' could not be found",
            "SILK2014 7:16: The type 'Missing' could not be found");

    /// <summary>The unknown interface may have a property that comes before both.</summary>
    [Theory]
    [InlineData("v.G")]
    [InlineData("v.G = 1")]
    [InlineData("v.G.Other")]
    [InlineData("v.G.Other()")]
    [InlineData("Int.TryParse(\"1\", &v.G)")]
    public void PropertyThatIsAmbiguousBetweenKnownInterfaces_IsNotReported(string statement)
        => AssertDiagnostics(
            $$"""
            {{Declarations}}
            interface I : Missing, Left, Right { func F() { {{OnSelf(statement)}} } }
            func Use(v: I) { {{statement}} }
            func Main() { }
            """,
            "SILK2014 4:15: The type 'Missing' could not be found");

    /// <summary>The unknown property may be one that can be assigned in any member, or on any struct.</summary>
    [Fact]
    public void ChangeOfAStructThatMayNotChange_IsNotReported()
        => AssertDiagnostics(
            $$"""
            {{Declarations}}
            struct S : Missing, Known { var P: Int get() { self.Place = Point(); Place.X = 1; return 1 } }
            func Use(s: S) { s.Place = Point(); s.Place.X = 1; s.Place.Move() }
            func Main() { }
            """,
            "SILK2014 4:12: The type 'Missing' could not be found");

    /// <summary>What is held by a name alone that the unknown supertype may have is the same.</summary>
    [Fact]
    public void ChangeOfAStructInAnInheritedName_IsNotReported()
        => AssertDiagnostics(
            $$"""
            {{Declarations}}
            class C : Missing, Known { func F() { At.X = 1; At.Move() } }
            func Main() { }
            """,
            "SILK2014 4:11: The type 'Missing' could not be found");

    [Fact]
    public void MemberOfABaseClass_IsNotReported()
        => AssertDiagnostics(
            """
            open class Base { let Size: Int = 1; func Get(): Int = 1 }
            class C : Base(), Missing
            func Use(c: C) { c.Size = 1; c.Get }
            func Main() { }
            """,
            "SILK2014 2:19: The type 'Missing' could not be found");

    /// <summary>What the base class itself declares hides what it inherits, also on <c>super</c>.</summary>
    [Fact]
    public void MemberOnSuper_IsReportedIfTheBaseClassDeclaresIt()
        => AssertDiagnostics(
            """
            interface Known { let Size: Int; func Get(): Int = 1 }
            open class Base : Missing, Known { let Own: Int = 1; func Mine() { } }
            class C : Base() { func F() { super.Size = 1; super.Get } }
            class D : Base() { func F() { super.Own = 1; super.Mine } }
            func Main() { }
            """,
            "SILK2014 2:19: The type 'Missing' could not be found",
            "SILK2022 4:37: Cannot assign to 'Own' because it is declared with 'let'; declare it with 'var' to allow changes",
            "SILK2084 4:52: 'Base.Mine' is a method and must be called");

    [Fact]
    public void MemberOfADotNetBaseClass_IsNotReported()
        => AssertDiagnostics(
            """
            class C : System.IO.StringWriter(), Missing
            func Use(c: C) { c.Encoding = 1; c.Dispose; Print(c.CoreNewLine) }
            func Main() { }
            """,
            "SILK2014 1:37: The type 'Missing' could not be found");

    /// <summary>
    /// Only a base class can give a class a static member, and nothing gives a struct one. A .NET interface may give an
    /// interface one.
    /// </summary>
    [Fact]
    public void MemberUsedThroughTheType_IsReportedUnlessTheBaseClassIsUnknown()
        => AssertDiagnostics(
            $$"""
            {{Declarations}}
            class C : Missing, Known
            struct S : Missing, Known
            interface I : Missing, Known
            func Main() { C.Size; C.Get; let c: C = .Size; I.Size; S.Size }
            """,
            "SILK2014 4:11: The type 'Missing' could not be found",
            "SILK2014 5:12: The type 'Missing' could not be found",
            "SILK2014 6:15: The type 'Missing' could not be found",
            "SILK2067 7:58: 'S.Size' is not static; use it through a value of type 'S'");

    /// <summary>
    /// The code of a nested class has no object of the class around it, whose base class is known, so the name alone means
    /// nothing that the unknown interface may have.
    /// </summary>
    [Fact]
    public void MemberOfTheClassAroundANestedClass_IsReportedIfTheBaseClassIsKnown()
        => AssertDiagnostics(
            """
            class W : System.IO.StringWriter(), Missing {
            class In { func F() { Null; Encoding } }
            }
            func Main() { }
            """,
            "SILK2014 1:37: The type 'Missing' could not be found",
            "SILK2072 2:23: 'W.Null' is static; use it through the type 'W'",
            "SILK2067 2:29: 'W.Encoding' is not static; use it through a value of type 'W'");

    /// <summary>They are no members.</summary>
    [Fact]
    public void KeywordAfterAType_IsReported()
        => AssertDiagnostics(
            """
            class C : Missing
            func Main() { C.self; C.init }
            """,
            "SILK2014 1:11: The type 'Missing' could not be found",
            "SILK2015 2:15: 'Type.self' is not yet supported by the compiler",
            "SILK2015 2:23: 'Type.init' is not yet supported by the compiler");

    /// <summary>What the type itself declares comes before what it inherits.</summary>
    [Theory]
    [InlineData("v.Own = 2", "SILK2022 6:3: Cannot assign to 'Own' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("v.Own.Other", "SILK2065 6:7: The type 'Int' has no member named 'Other'")]
    [InlineData("v.Size = 1", "SILK2022 6:3: Cannot assign to 'Size' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("v.Mine", "SILK2084 6:3: 'C.Mine' is a method and must be called")]
    [InlineData("v.Mine = 1", "SILK2024 6:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("v.OwnAt.X = 1", "SILK2087 6:9: Cannot change 'X' because 'OwnAt' is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("Int.TryParse(\"1\", &v.Own)", "SILK2093 6:20: '&' needs a variable, and a property is not one")]
    public void MemberThatTheTypeDeclares_IsReported(string statement, string error)
        => AssertDiagnostics(
            $$"""
            {{Declarations}}
            class C : Missing, Known { let Own: Int = 1; let OwnAt: Point = Point(); override let Size: Int = 1; func Mine() { } }
            func Use(v: C) {
            {{statement}}
            }
            func Main() { }
            """,
            "SILK2014 4:11: The type 'Missing' could not be found",
            error);

    /// <summary>What a known method returns has a known type, whose errors are reported.</summary>
    [Theory]
    [InlineData("v.Get().Other", "SILK2065 6:9: The type 'Int' has no member named 'Other'")]
    public void ErrorAfterAKnownCall_IsReported(string statement, string error)
        => AssertDiagnostics(
            $$"""
            {{Declarations}}
            class C : Missing, Known
            func Use(v: C) {
            {{statement}}
            }
            func Main() { }
            """,
            "SILK2014 4:11: The type 'Missing' could not be found",
            error);

    /// <summary>
    /// An interface with a syntax error may declare the same member with a closer type, so what the complete one says about it
    /// is not known to be what the member is.
    /// </summary>
    [Theory]
    [InlineData("interface K : I, J", "k.P + 1")]
    [InlineData("interface K : J, I", "k.P + 1")]
    [InlineData("interface K : I, J", "k.P.Length")]
    [InlineData("interface K : I, J { func H(): Int = P + 1 }", "1")]
    [InlineData("interface K : I, J { func H(): Int = self.P + 1 }", "1")]
    [InlineData("abstract class K : I, J", "k.P + 1")]
    [InlineData("interface L : J; interface K : I, L", "k.P + 1")]
    public void MemberThatAnIncompleteInterfaceMayDeclareCloser_IsNotReported(string declaration, string value)
        => AssertDiagnostics(
            $$"""
            interface I { let P: Any? }
            interface J {
            letx P: Int
            }
            {{declaration}}
            func G(k: K): Int = {{value}}
            func Main() { }
            """,
            "SILK1014 3:1: Expected member declaration, got 'letx'");

    /// <summary>What the type itself declares comes before what the incomplete interface may declare.</summary>
    [Fact]
    public void MemberDeclaredBesideAnIncompleteInterface_IsReported()
        => AssertDiagnostics(
            """
            interface J {
            letx P: Int
            }
            interface K : J { let Own: Any? }
            func G(k: K): Int = k.Own + 1
            func Main() { }
            """,
            "SILK1014 2:1: Expected member declaration, got 'letx'",
            "SILK2020 5:27: Operator '+' cannot be applied to operands of type 'Any?' and 'Int'");

    /// <summary>A value whose own header has no error is not affected by the header of the type that it is used in.</summary>
    [Fact]
    public void MemberOfAKnownTypeInATypeWithABrokenHeader_IsReported()
        => AssertDiagnostics(
            """
            interface Known { let Size: Int }
            class C : Missing, Known { func F(k: Known) { k.Size = 1 } }
            func Main() { }
            """,
            "SILK2014 2:11: The type 'Missing' could not be found",
            "SILK2022 2:49: Cannot assign to 'Size' because it is declared with 'let'; declare it with 'var' to allow changes");

    private static string OnSelf(string statement)
        => statement.Replace("v.", "self.", StringComparison.Ordinal).Replace("(v)", "(self)", StringComparison.Ordinal);
}
