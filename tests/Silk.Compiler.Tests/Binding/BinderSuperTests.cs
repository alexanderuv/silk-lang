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
        "SILK2015 1:16: Implementing a .NET interface is not yet supported by the compiler")]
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

    /// <summary>
    /// <c>super</c> also reaches the interfaces that the class lists, after its base class. None of their members has an
    /// implementation yet, and the base class supplies those of <c>Any</c>.
    /// </summary>
    [Theory]
    [InlineData("super.F()", "SILK2234 4:18: Cannot call 'I.F' with 'super' because it is abstract")]
    [InlineData("super<J>.F()", "SILK2234 4:21: Cannot call 'I.F' with 'super' because it is abstract")]
    [InlineData("super<J>@C.F()", "SILK2234 4:23: Cannot call 'I.F' with 'super' because it is abstract")]
    [InlineData("Print(super.P)", "SILK2234 4:24: Cannot call 'I.P' with 'super' because it is abstract")]
    [InlineData("super<J>.P += 1", "SILK2234 4:21: Cannot call 'I.P' with 'super' because it is abstract")]
    [InlineData("super.P = 1", "SILK2234 4:18: Cannot call 'I.P' with 'super' because it is abstract")]
    [InlineData("super<J>.Missing()", "SILK2065 4:21: The type 'J' has no member named 'Missing'")]
    [InlineData("super.Missing()", "SILK2065 4:18: The type 'A' has no member named 'Missing'")]
    [InlineData("super<I>.F()", "SILK2233 4:18: 'C' does not list 'I' as a base type, so 'super<I>' is not available")]
    [InlineData("super<J>.ToString()", "SILK2015 4:21: Using a member of 'Any' on 'super' of an interface is not yet supported by the compiler")]
    [InlineData("super.G(); super<A>.G(); super.ToString()")]
    public void SuperInAClassWithAnInterface_FindsItsMembers(string statement, params string[] errors)
        => AssertErrors(
            $"interface I {{ func F(); func G(); var P: Int }}; interface J : I\nopen class A {{ func G() {{ }} }}\nabstract class C : A(), J {{\nfunc H() {{ {statement} }} }}\nfunc Main() {{ }}",
            errors);

    /// <summary>
    /// No part of an interface can have code yet, which is reported where the code is, and not again at its <c>super</c> or
    /// where a class uses the member on <c>super</c>.
    /// </summary>
    [Fact]
    public void SuperOfMembersWithABody_IsNotReportedAgain()
        => AssertErrors(
            """
            interface I { func F(): Int = 1 }
            interface J : I { func G() { super.F(); super<I>.F() }; let P: Int = super.F() }
            class C : I { func G(): Int = super.F() + super<I>.F() }
            func Main() { }
            """,
            "SILK2015 1:20: An interface member with a body is not yet supported by the compiler",
            "SILK2015 2:24: An interface member with a body is not yet supported by the compiler",
            "SILK2224 2:70: An interface cannot have a property initializer");

    /// <summary>
    /// A call considers the methods of every interface that the class lists, and any other use takes a property.
    /// </summary>
    [Fact]
    public void SuperInAClassWithSeveralInterfaces_FindsTheMemberThatFits()
        => AssertErrors(
            """
            interface I { func F(n: Int): Int; func P(): Int; let Q: Int }
            interface J { func F(s: String): Int; let P: Int; func Q(): Int; func F(n: Int): Int }
            abstract class C : I, J {
                func G() {
                    super.F(1)
                    super.F("")
                    super.P()
                    super.P
                    super.Q()
                    super.Q
                    super.F(true)
                }
            }
            func Main() { }
            """,
            "SILK2234 5:15: Cannot call 'I.F' with 'super' because it is abstract",
            "SILK2234 6:15: Cannot call 'J.F' with 'super' because it is abstract",
            "SILK2234 7:15: Cannot call 'I.P' with 'super' because it is abstract",
            "SILK2234 8:15: Cannot call 'J.P' with 'super' because it is abstract",
            "SILK2234 9:15: Cannot call 'J.Q' with 'super' because it is abstract",
            "SILK2234 10:15: Cannot call 'I.Q' with 'super' because it is abstract",
            "SILK2055 11:15: No overload of 'I.F' accepts these arguments\n1:20: Candidate: I.F(n: Int)\n2:20: Candidate: J.F(s: String)");

    /// <summary>
    /// <c>super&lt;T&gt;</c> has only the members of <c>T</c>, and not those of another type that the class lists.
    /// </summary>
    [Fact]
    public void SuperOfAType_HasNoMembersOfAnotherListedInterface()
        => AssertErrors(
            """
            interface I { func F() }
            interface J { func X(); let Y: Int }
            open class A
            abstract class C : A(), I, J {
                func G() {
                    super<I>.X()
                    super<I>.Y
                    super<A>.X()
                    super<A>.Y
                }
            }
            func Main() { }
            """,
            "SILK2065 6:18: The type 'I' has no member named 'X'",
            "SILK2065 7:18: The type 'I' has no member named 'Y'",
            "SILK2065 8:18: The type 'A' has no member named 'X'",
            "SILK2065 9:18: The type 'A' has no member named 'Y'");

    /// <summary>
    /// Which of two members is meant makes no difference on <c>super</c>, because neither has an implementation.
    /// </summary>
    [Theory]
    [InlineData("super<Both>.F()", 13)]
    [InlineData("super.F()", 7)]
    public void SuperOfTwoMembersThatNoUseTellsApart_IsAbstract(string use, int column)
        => AssertErrors(
            $"interface I {{ func F(): IFormattable }}\ninterface J {{ func F(): IComparable }}\ninterface Both : I, J\nabstract class C : Both {{ func G() {{\n{use} }} }}\nfunc Main() {{ }}",
            $"SILK2234 5:{column}: Cannot call 'I.F' with 'super' because it is abstract");

    /// <summary>
    /// A type in the header that is not known may have a member that a plain <c>super</c> uses, but not one of the type in
    /// angle brackets.
    /// </summary>
    [Theory]
    [InlineData("super.Q(); super.Q; super.Q = 1; super<J>.X()", "SILK2234 5:43: Cannot call 'J.X' with 'super' because it is abstract")]
    [InlineData("super<J>.Q()", "SILK2065 5:10: The type 'J' has no member named 'Q'")]
    [InlineData("super<J>.Q", "SILK2065 5:10: The type 'J' has no member named 'Q'")]
    [InlineData("super<J>.Q = 1", "SILK2065 5:10: The type 'J' has no member named 'Q'")]
    [InlineData("super<A>.Q()", "SILK2065 5:10: The type 'A' has no member named 'Q'")]
    [InlineData("super<A>.Q", "SILK2065 5:10: The type 'A' has no member named 'Q'")]
    [InlineData("super<J>.X(1)", "SILK2006 5:12: Too many arguments for 'J.X': it takes 0")]
    [InlineData("super.X(1)")]
    [InlineData("super<K>.Q(); super<K>.Q")]
    public void SuperOfAKnownType_HasOnlyItsMembers_BesideAnUnknownOne(string statements, params string[] errors)
        => AssertErrors(
            $"interface J {{ func X() }}\ninterface K : Missing\nopen class A\nabstract class C : A(), J, K, Missing {{ func G() {{\n{statements} }} }}\nfunc Main() {{ }}",
            ["SILK2014 2:15: The type 'Missing' could not be found", "SILK2014 4:31: The type 'Missing' could not be found", .. errors]);
}
