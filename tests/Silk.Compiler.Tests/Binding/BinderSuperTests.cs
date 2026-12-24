using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Uses of <c>super</c> and of the labels of <c>self@T</c> and <c>super@T</c> that are errors (rules 5.5.9, 5.5.10 and 4.16.4).
/// </summary>
public sealed class BinderSuperTests
{
    private const string Shape = """
        abstract class Shape(let Id: Int) { abstract func Area(): Int; abstract var Side: Int; open func Name(): String = "shape"; private func Hidden() { }; let Fixed: Int = 3; class Part }
        abstract class Square(n: Int) : Shape(n) {

        """;

    private const string NoMember = "'super' must be followed by '.' and a member";
    private const string AbstractArea = "Cannot call 'Shape.Area' with 'super' because it is abstract";
    private const string AbstractSide = "Cannot call 'Shape.Side' with 'super' because it is abstract";

    [Theory]
    [InlineData("let a = super", $"SILK2230 3:20: {NoMember}")]
    [InlineData("super", $"SILK2230 3:12: {NoMember}")]
    [InlineData("(super).Name()", $"SILK2230 3:13: {NoMember}")]
    [InlineData("super?.Name()", $"SILK2230 3:12: {NoMember}")]
    [InlineData("super()", $"SILK2230 3:12: {NoMember}")]
    [InlineData("super[0]", $"SILK2230 3:12: {NoMember}")]
    [InlineData("super = self", $"SILK2230 3:12: {NoMember}")]
    [InlineData("super++", $"SILK2230 3:12: {NoMember}")]
    [InlineData("Print(super)", $"SILK2230 3:18: {NoMember}")]
    [InlineData("let a = super<Shape>", $"SILK2230 3:20: {NoMember}")]
    [InlineData("super.Area()", $"SILK2234 3:18: {AbstractArea}")]
    [InlineData("super<Shape>@Square.Area()", $"SILK2234 3:32: {AbstractArea}")]
    [InlineData("Print(super.Side)", $"SILK2234 3:24: {AbstractSide}")]
    [InlineData("super.Side = 1", $"SILK2234 3:18: {AbstractSide}")]
    [InlineData("super.Side += 1", $"SILK2234 3:18: {AbstractSide}")]
    [InlineData("super.Side++", $"SILK2234 3:18: {AbstractSide}")]
    [InlineData("super.Missing()", "SILK2065 3:18: The type 'Shape' has no member named 'Missing'")]
    [InlineData("Print(super.Missing)", "SILK2065 3:24: The type 'Shape' has no member named 'Missing'")]
    [InlineData("super.Missing = 1", "SILK2065 3:18: The type 'Shape' has no member named 'Missing'")]
    [InlineData("super.F()", "SILK2065 3:18: The type 'Shape' has no member named 'F'")]
    [InlineData("super.Hidden()", "SILK2066 3:18: 'Hidden' is private and cannot be used here")]
    [InlineData("super.Fixed = 1", "SILK2022 3:18: Cannot assign to 'Fixed' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("super<String>.Name()", "SILK2233 3:18: 'Square' does not list 'String' as a base type, so 'super<String>' is not available")]
    [InlineData("super<Any>.Name()", "SILK2233 3:18: 'Square' does not list 'Any' as a base type, so 'super<Any>' is not available")]
    [InlineData("super<Nope>.Name()", "SILK2014 3:18: The type 'Nope' could not be found")]
    [InlineData("super@Shape.Name()", "SILK2235 3:18: There is no enclosing type named 'Shape'")]
    [InlineData("self@Shape.Name()", "SILK2235 3:17: There is no enclosing type named 'Shape'")]
    [InlineData("super.init(1)", "SILK2015 3:12: 'super.init(...)' is not yet supported by the compiler")]
    public void WrongUse_IsReportedOnce(string statement, string error)
        => AssertErrors($"{Shape}func F() {{ {statement} }} }}\nfunc Main() {{ }}", error);

    [Theory]
    [InlineData("func F(n: Int = super.Fixed) { }", "SILK2232 3:17: 'super' cannot be used in a default value")]
    [InlineData("func F(n: Int = super) { }", "SILK2232 3:17: 'super' cannot be used in a default value")]
    [InlineData("init(s: String = super.Name()) { self.init(1) }", "SILK2232 3:18: 'super' cannot be used in a default value")]
    [InlineData("class Inner { func F() { self@Square.Name() } }", "SILK2236 3:31: 'Square' has no object here; a nested class does not hold an object of the class around it")]
    [InlineData("class Inner { func F() { super@Square.Name() } }", "SILK2236 3:32: 'Square' has no object here; a nested class does not hold an object of the class around it")]
    [InlineData("class Inner { func F() { super.Name() } }", "SILK2065 3:32: The type 'Any' has no member named 'Name'")]
    public void WrongMember_IsReportedOnce(string member, string error)
        => AssertErrors($"{Shape}{member} }}\nfunc Main() {{ }}", error);

    [Theory]
    [InlineData("func F() { super.G() }", "SILK2231 1:12: 'super' can only be used in a member of a class, struct or interface")]
    [InlineData("func F() { let a = super }", "SILK2231 1:20: 'super' can only be used in a member of a class, struct or interface")]
    [InlineData("func F(n: Int = super.G()) { }", "SILK2231 1:17: 'super' can only be used in a member of a class, struct or interface")]
    [InlineData("let F: Int = super.G()", "SILK2231 1:14: 'super' can only be used in a member of a class, struct or interface")]
    [InlineData("func F() { self@T.G() }", "SILK2101 1:12: 'self' can be used only in a member of a type")]
    public void UseOutsideAType_IsReportedOnce(string declaration, string error) => AssertErrors($"{declaration}\nfunc Main() {{ }}", error);

    [Theory]
    [InlineData("self.init(super.Fixed)", "super")]
    [InlineData("self.init(super<Shape>.Fixed)", "super<Shape>")]
    public void SuperInADelegation_IsReportedOnce(string call, string super)
    {
        var (_, diagnostics, text) = Analyze($"{Shape}init() {{ {call} }} }}\nfunc Main() {{ }}");
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal((3, 20), text.GetLineAndColumn(diagnostic.Span.Start));
        Assert.Equal(super.Length, diagnostic.Span.Length);
        Assert.StartsWith("'super' cannot be used", diagnostic.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The type that is not known, which has been reported, may have the member (V7-100).
    /// </summary>
    [Theory]
    [InlineData("class C : Nope() { func F() { super.F(); super<Nope>.F(); super.X += 1; super<Int>.F() } }", "SILK2014 1:11: The type 'Nope' could not be found")]
    [InlineData(
        "class C : B(), IDisposable { func F() { super.F(); super.X = 1; super.G(1); super<IDisposable>.F() } }; open class B { func G() { } }",
        "SILK2015 1:16: An interface on a class is not yet supported by the compiler")]
    [InlineData("struct S : IDisposable { func F() { super.F() } }", "SILK2015 1:12: An interface on a struct is not yet supported by the compiler")]
    [InlineData("struct S { func F() { super.F() } }", "SILK2015 1:23: 'super' in a struct is not yet supported by the compiler")]
    public void MemberOfAnUnknownType_IsNotReportedAgain(string declaration, string error)
        => AssertErrors($"{declaration}\nfunc Main() {{ }}", error);

    /// <summary>
    /// The override in 'B' is the one that would run. Code in 'A' sees only what it overrides, which must not run instead.
    /// </summary>
    [Fact]
    public void ProtectedOverrideThatOnlyTheBaseClassShows_IsNotSkipped()
        => AssertErrors(
            """
            open class A {
                protected open func F(): Int = 1
                protected open var P: Int = 1
                open var Q: Int = 1
                    protected set
                class D : B() {
                    func G() { super.F(); super.P; super.Q = 1 }
                }
            }
            open class B : A() {
                override func F(): Int = 2
                override var P: Int = 2
                override var Q: Int = 2
            }
            func Main() { }
            """,
            "SILK2015 7:26: Using a 'protected' member of a base class is not yet supported by the compiler",
            "SILK2015 7:37: Using a 'protected' member of a base class is not yet supported by the compiler",
            "SILK2015 7:46: Using a 'protected' member of a base class is not yet supported by the compiler");

    /// <summary>
    /// The type of a member can be inferred from the one that it overrides.
    /// </summary>
    [Fact]
    public void InferredType_CanComeFromSuper()
        => AssertNoDiagnostics(
            """
            open class A { open func F() = 1; open let P = 2; open func G() = F() }
            class B : A() { override func F() = super.F() + 1; override let P = super.P; override func G() = super.G() }
            func Main() { let sum: Int = B().F() + B().P + B().G() }
            """);

    /// <summary>
    /// A member of the class itself needs every property, but a property of the base class can be read before that (rule 4.7.3).
    /// </summary>
    [Fact]
    public void SuperInConstruction_NeedsWhatSelfNeeds()
        => AssertErrors(
            """
            open class A { open var P: Int = 1; open func F(): Int = 1 }
            class B : A() {
                let Late: Int
                let Read: Int = super.P
                init { super.P = 2; super.F(); Late = 1; super.F() }
            }
            func Main() { }
            """,
            "SILK2144 5:31: 'F' cannot be used until property 'Late' is assigned");
}
