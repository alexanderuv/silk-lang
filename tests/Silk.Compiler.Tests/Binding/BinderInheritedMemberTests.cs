using Silk.Compiler.Binding;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The levels in which a class finds its own members, the inherited ones and what is outside it (rules 4.17.5 and 4.17.6),
/// and where the defaults of its interfaces come among them (rule 4.10.3).
/// </summary>
public sealed class BinderInheritedMemberTests
{
    /// <summary>
    /// Binds <paramref name="declarations"/> with <paramref name="statements"/> as the body of <c>Main</c>, and returns
    /// the function that the last one calls, written <c>Type.Name(types)</c>.
    /// </summary>
    private static string CalledInMain(string declarations, string statements)
        => Describe(MainOf(AssertNoDiagnostics($"{declarations}\nfunc Main() {{ {statements} }}")).Statements[^1]);

    private static string Describe(BoundStatement statement)
    {
        var function = Assert.IsType<BoundCallExpression>(Assert.IsType<BoundExpressionStatement>(statement).Expression).Function;
        var name = $"{function.Name}({string.Join(", ", function.Parameters.Select(static parameter => parameter.Type.Name))})";
        return function.ContainingType is { } type ? $"{type.Name}.{name}" : name;
    }

    /// <summary>
    /// A call in a class tries its own members first, then the inherited ones, those of the top level and the built-in functions,
    /// and passes over a level where nothing fits it. A local whose value cannot be called hides nothing.
    /// </summary>
    [Theory]
    [InlineData("Own()", "C.Own()")]
    [InlineData("FromB()", "B.FromB()")]
    [InlineData("FromA()", "A.FromA()")]
    [InlineData("FromA(1)", "FromA(Int)")]
    [InlineData("Outside()", "Outside()")]
    [InlineData("Print(1)", "A.Print(Int)")]
    [InlineData("Print(\"a\")", "Print(Any)")]
    [InlineData("let FromA = 1; FromA()", "A.FromA()")]
    public void CallInAClass_TakesTheInnermostLevelThatFits(string statements, string expected)
    {
        var program = AssertNoDiagnostics(
            $$"""
            open class A { func FromA() { }; func Print(value: Int) { } }
            open class B : A() { func FromB() { } }
            class C : B() { func Own() { }; func Test() { {{statements}} } }
            func Own() { }
            func FromB() { }
            func FromA() { }
            func FromA(n: Int) { }
            func Outside() { }
            func Main() { }
            """);

        Assert.Equal(expected, Describe(program.Functions.Single(static function => function.Symbol.Name == "Test").Statements[^1]));
    }

    /// <summary>
    /// A name that is not called means the first of the same levels that has it. Each declaration has a type of its own.
    /// </summary>
    [Theory]
    [InlineData("let N = 1.5; let found: Double = N")]
    [InlineData("let found: Int = N")]
    [InlineData("let found: String = Far")]
    [InlineData("let found: Bool = Top")]
    public void NameInAClass_MeansTheInnermostDeclaration(string statements)
        => AssertNoDiagnostics(
            $$"""
            open class A { let Far: String = "" }
            open class B : A() { let N: Int = 1 }
            class C : B() { func Test() { {{statements}} } }
            let N: Bool = true
            let Far: Bool = true
            let Top: Bool = true
            func Main() { }
            """);

    /// <summary>
    /// The overloads of the subclass come first, also where one of the base class fits better. An override counts where the
    /// member was first declared, so it changes nothing (rule 4.17.6).
    /// </summary>
    [Theory]
    [InlineData("C().F(1)", "C.F(Long)")]
    [InlineData("C().F(\"a\")", "A.F(String)")]
    [InlineData("WithOverride().F(1)", "WithOverride.F(Long)")]
    [InlineData("OnlyOverride().F(1)", "OnlyOverride.F(Int)")]
    [InlineData("OnlyOverride().F(\"a\")", "A.F(String)")]
    [InlineData("OverrideBelow().F(1)", "Middle.F(Long)")]
    public void OverloadsOfTheSubclass_ComeFirst(string call, string expected)
        => Assert.Equal(expected, CalledInMain(
            """
            open class A { open func F(x: Int) { }; func F(s: String) { } }
            class C : A() { func F(x: Long) { } }
            class WithOverride : A() { func F(x: Long) { }; override func F(x: Int) { } }
            open class Middle : A() { func F(x: Long) { } }
            class OverrideBelow : Middle() { override func F(x: Int) { } }
            class OnlyOverride : A() { override func F(x: Int) { } }
            """,
            call));

    /// <summary>
    /// A member of the base class wins over a default with the same parameter types, so the class implements the interface
    /// without one of its own (rule 4.11).
    /// </summary>
    [Theory]
    [InlineData("C().F()", "A.F()")]
    [InlineData("Below().F()", "A.F()")]
    [InlineData("let i: I = C(); i.F()", "I.F()")]
    public void MemberOfTheBaseClass_WinsOverADefault(string statements, string expected)
        => Assert.Equal(expected, CalledInMain(
            """
            interface I { func F() { } }
            open class A { func F() { } }
            open class C : A(), I
            class Below : C()
            """,
            statements));

    /// <summary>
    /// A default is a candidate only where no member of the class and its base classes fits, also where the default fits better
    /// (rule 4.10.3).
    /// </summary>
    [Theory]
    [InlineData("C().F(1)", "A.F(Long)")]
    [InlineData("C().F(\"a\")", "I.F(String)")]
    [InlineData("C().G(1)", "C.G(Any)")]
    [InlineData("C().G()", "I.G()")]
    public void Default_IsACandidateOnlyWhereNoMemberOfTheClassFits(string call, string expected)
        => Assert.Equal(expected, CalledInMain(
            """
            interface I { func F(x: Int) { }; func F(s: String) { }; func G(x: Int) { }; func G() { } }
            open class A { func F(x: Long) { } }
            class C : A(), I { func G(x: Any) { } }
            """,
            call));
}
