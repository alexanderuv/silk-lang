using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The members of <c>Any</c> used through a class that the program declares, as in
/// <see cref="StructMembersOfAnyTests"/>. A class cannot declare any of them (rules 4.9.4 and 4.9.6).
/// </summary>
public sealed class ClassMembersOfAnyTests
{
    [Fact]
    public Task OwnOverload_ComesBeforeTheMethodOfAny_WhereItFits() => AssertRunsAsync("""
        class M {
            func ToString(digits: Int = 2): String = "digits $digits"
            func GetHashCode(seed: Int): Int = seed
            func Equals(n: Int): String = "own"
            func GetType(n: Int): String = "type $n"
            func Finalize(n: Int): String = "finalize $n"
            func ByName(): String = "${ToString()}, ${GetHashCode(3)}, ${Equals(1)}, ${Equals("a")}, ${GetType(1)}, ${GetType().Name}"
        }
        func Main() {
            let m = M()
            Print("${m.ToString()}, ${m.ToString(3)}, $m")
            Print("${m.GetHashCode(3)} ${m.GetHashCode() == m.GetHashCode()}")
            Print("${m.Equals(1)}, ${m.Equals(m)}, ${m.Equals("a")}")
            Print("${m.GetType(1)}, ${m.GetType().Name}, ${m.Finalize(2)}")
            Print(m.ByName())
        }
        """, "digits 2, digits 3, M\n3 true\nown, true, false\ntype 1, M, finalize 2\ndigits 2, 3, own, false, type 1, M\n");

    [Fact]
    public Task StaticMember_IsUsedThroughTheClass_AndByItsNameAloneInside() => AssertRunsAsync("""
        class P(let X: Int, let Same: Bool = ReferenceEquals("a", 1)) {
            func ByName(other: Any): String = "${ReferenceEquals(self, other)} ${Equals(self, other)} ${Equals(other)}"
            func ThroughTheType(): String = "${P.ReferenceEquals(self, self)} ${P.Equals(self, P(1))}"
        }
        class Overloads {
            func ReferenceEquals(a: Int, b: Int): String = "own"
            func ByName(): String = "${ReferenceEquals(1, 1)} ${ReferenceEquals("a", 1)}"
        }
        func ReferenceEquals(a: P, b: P): String = "function"
        func Main() {
            let p = P(1)
            Print("${P.ReferenceEquals(p, p)} ${P.ReferenceEquals(p, P(1))} ${P.Equals(p, p)} ${P.Equals(p, P(1))} ${P.Equals(1, 1)}")
            Print("${p.ByName(p)} ${p.ByName(P(1))} ${p.ThroughTheType()} ${p.Same}")
            Print("${Overloads().ByName()} ${Overloads.ReferenceEquals(1, 1)} ${ReferenceEquals(p, p)}")
        }
        """, "true false true false true\ntrue true true false false false true false false\nown false false function\n");

    [Theory]
    [InlineData("P(1).ReferenceEquals(1, 1)", "SILK2072 3:6: 'P.ReferenceEquals' is static; use it through the type 'P'")]
    [InlineData("P(1).MemberwiseClone()", "SILK2066 3:6: 'MemberwiseClone' is protected and cannot be used here")]
    [InlineData("P(1).Finalize()", "SILK2066 3:6: 'Finalize' is protected and cannot be used here")]
    [InlineData("P.Finalize()", "SILK2066 3:3: 'Finalize' is protected and cannot be used here")]
    [InlineData("let f = P(1).MemberwiseClone", "SILK2066 3:14: 'MemberwiseClone' is protected and cannot be used here")]
    [InlineData("P.GetHashCode()", "SILK2067 3:3: 'P.GetHashCode' is not static; use it through a value of type 'P'")]
    [InlineData("P.Equals(1)", "SILK2050 3:11: No argument for parameter 'objB' of 'Any.Equals'")]
    [InlineData("P(1).Equals(1, 1)", "SILK2006 3:16: Too many arguments for 'Any.Equals': it takes 1")]
    public void OtherUse_IsAnError(string statement, string expected)
        => AssertDiagnostics($"class P(let X: Int)\nfunc Main() {{\n{statement}\n}}", expected);

    [Theory]
    [InlineData("MemberwiseClone()", "SILK2066 2:1: 'MemberwiseClone' is protected and cannot be used here")]
    [InlineData("self.MemberwiseClone()", "SILK2066 2:6: 'MemberwiseClone' is protected and cannot be used here")]
    [InlineData("Finalize()", "SILK2066 2:1: 'Finalize' is protected and cannot be used here")]
    [InlineData("self.ReferenceEquals(1, 1)", "SILK2072 2:6: 'P.ReferenceEquals' is static; use it through the type 'P'")]
    public void OtherUseInTheClass_IsAnError(string statement, string expected)
        => AssertDiagnostics($"class P {{ func Use() {{\n{statement}\n}} }}\nfunc Main() {{ }}", expected);

    [Fact]
    public void Declaration_IsAnError() => AssertDiagnostics("""
        class P(let ReferenceEquals: Int) {
            func ToString(): String = "p"
            func Equals(other: Any): Bool = true
            func GetHashCode(): Int = 1
            func GetType(): Int = 1
            func Finalize() { }
            func MemberwiseClone(): P = self
            func Equals(a: Any, b: Any): Bool = true
        }
        func Main() { P(1).Finalize() }
        """,
        "SILK2129 1:13: 'ReferenceEquals' would hide the inherited method 'Any.ReferenceEquals'",
        "SILK2122 2:10: 'ToString' must be marked 'override' because it overrides 'Any.ToString'",
        "SILK2122 3:10: 'Equals' must be marked 'override' because it overrides 'Any.Equals'",
        "SILK2122 4:10: 'GetHashCode' must be marked 'override' because it overrides 'Any.GetHashCode'",
        "SILK2129 5:10: 'GetType' would hide the inherited method 'Any.GetType'",
        "SILK2129 6:10: 'Finalize' would hide the inherited method 'Any.Finalize'",
        "SILK2129 7:10: 'MemberwiseClone' would hide the inherited method 'Any.MemberwiseClone'",
        "SILK2129 8:10: 'Equals' would hide the inherited method 'Any.Equals'");
}
