using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Which code can use a <c>protected</c> member, and on which receiver (rule 4.5.6), and which declarations can show a
/// <c>protected</c> type (rule 4.5.3).
/// </summary>
public sealed class BinderProtectedMemberTests
{
    private const string Classes = """
        open class A { protected func F() { }; protected var P: Int = 1; protected class T; protected init(n: Int) { }; init() { }; var Q: Int = 1
            protected set
        }
        open class B : A() { }

        """;

    /// <summary>
    /// The uses are in a class <c>C</c> that extends <c>B</c>, and in a class nested in it.
    /// </summary>
    [Theory]
    [InlineData("F(); self.F(); super.F(); super<B>.F(); self@C.F(); c.F()")]
    [InlineData("P = 1; self.P += 1; super.P++; c.P")]
    [InlineData("Q = 1; self.Q += 1; super.Q++; c.Q = 1")]
    [InlineData("T(); A.T(); B.T(); C.T(); let t: A.T = T()")]
    [InlineData("a.F()", "SILK2255 6:3: 'A.F' is protected; in 'C' it needs a receiver of type 'C'")]
    [InlineData("b.F()", "SILK2255 6:3: 'A.F' is protected; in 'C' it needs a receiver of type 'C'")]
    [InlineData("a.P", "SILK2255 6:3: 'A.P' is protected; in 'C' it needs a receiver of type 'C'")]
    [InlineData("a.P = 1", "SILK2255 6:3: 'A.P' is protected; in 'C' it needs a receiver of type 'C'")]
    [InlineData("a.P()", "SILK2255 6:3: 'A.P' is protected; in 'C' it needs a receiver of type 'C'")]
    [InlineData("a.Q = 1", "SILK2085 6:3: Cannot assign to 'A.Q' because its setter is protected; in 'C' it needs a receiver of type 'C'")]
    [InlineData("a.Q++", "SILK2085 6:3: Cannot assign to 'A.Q' because its setter is protected; in 'C' it needs a receiver of type 'C'")]
    [InlineData("a.Q")]
    [InlineData("A.F()", "SILK2067 6:3: 'A.F' is not static; use it through a value of type 'A'")]
    [InlineData("a.T()", "SILK2072 6:3: 'A.T' is static; use it through the type 'A'")]
    public void UseInASubclass_NeedsAReceiverOfTheSubclass(string statement, params string[] errors)
    {
        AssertErrors($"{Classes}class C : B() {{ func Use(a: A, b: B, c: C) {{\n{statement} }} }}\nfunc Main() {{ }}", errors);
        if (errors is not [])
            AssertErrors($"{Classes}class C : B() {{ class N {{ func Use(a: A, b: B, c: C) {{\n{statement} }} }} }}\nfunc Main() {{ }}", errors);
    }

    [Theory]
    [InlineData("a.F()", "SILK2066 6:3: 'F' is protected and cannot be used here")]
    [InlineData("b.P", "SILK2066 6:3: 'P' is protected and cannot be used here")]
    [InlineData("a.Q = 1", "SILK2085 6:3: Cannot assign to 'A.Q' because its setter is protected")]
    [InlineData("B.T()", "SILK2066 6:3: 'T' is protected and cannot be used here")]
    public void UseOutside_IsNotAccessible(string statement, string error)
    {
        AssertErrors($"{Classes}func Use(a: A, b: B) {{\n{statement} }}\nfunc Main() {{ }}", error);
        AssertErrors($"{Classes}class C {{ func Use(a: A, b: B) {{\n{statement} }} }}\nfunc Main() {{ }}", error);
    }

    /// <summary>
    /// A subclass calls a <c>protected</c> constructor only for the base part of its objects.
    /// </summary>
    [Theory]
    [InlineData("class C : Base(1) { }")]
    [InlineData("class C : Base { init() : super(1) { } }")]
    [InlineData("class C : Base(1) { func F() { Base(1) } }", "SILK2066 2:32: 'Base' is protected and cannot be used here")]
    [InlineData("class C : Base(1) { class N { func F() { Base(1) } } }", "SILK2066 2:42: 'Base' is protected and cannot be used here")]
    public void Constructor_CreatesOnlyTheBasePart(string declaration, params string[] errors)
        => AssertErrors($"open class Base {{ protected init(n: Int) {{ }}; func Create(): Base = Base(2) }}\n{declaration}\nfunc Main() {{ }}", errors);

    [Theory]
    [InlineData("protected func G(t: T): T = t")]
    [InlineData("protected let G = T()")]
    [InlineData("private func G(t: T): T = t")]
    [InlineData("protected class N { func G(t: T): T = t }")]
    [InlineData("class N { private func G(t: T): T = t }")]
    [InlineData("func G(t: T) { }", "SILK2160 6:11: 'G' is 'public' but shows the type 'T', which is 'protected'")]
    [InlineData("internal func G(t: T) { }", "SILK2160 6:20: 'G' is 'internal' but shows the type 'T', which is 'protected'")]
    [InlineData("let G = T()", "SILK2160 6:5: 'G' is 'public' but shows the type 'T', which is 'protected'")]
    [InlineData("open class N { protected func G(t: T) { } }", "SILK2160 6:36: 'G' is 'protected' but shows the type 'T', which is 'protected'")]
    public void InheritedProtectedType_IsShownOnlyWhereSubclassesAre(string member, params string[] errors)
        => AssertErrors($"{Classes}class C : B() {{\n{member} }}\nfunc Main() {{ }}", errors);

    /// <summary>
    /// The error is about the overload that the code could use on another object, wherever the class declares it.
    /// </summary>
    [Theory]
    [InlineData("private func G() { }; protected func G(x: Int) { }")]
    [InlineData("protected func G(x: Int) { }; private func G() { }")]
    public void OverloadThatAnotherReceiverHas_IsReportedBeforeAPrivateOne(string overloads)
        => AssertErrors(
            $"open class A {{ {overloads} }}\nclass B : A() {{ func F(a: A) {{\na.G(1) }} }}\nfunc Main() {{ }}",
            "SILK2255 3:3: 'A.G' is protected; in 'B' it needs a receiver of type 'B'");
}
