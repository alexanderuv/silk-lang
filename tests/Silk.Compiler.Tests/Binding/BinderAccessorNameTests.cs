using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The members of a class or struct that .NET would match with an interface member although one is a method and the other the
/// accessor of a property (rule 4.10.7).
/// </summary>
public sealed class BinderAccessorNameTests
{
    private const string Main = "\nfunc Main() { }";

    [Theory]
    [InlineData("class C : A, B { override let X: Int = 1 }", 31)]
    [InlineData("struct C : A, B { override let X: Int = 1 }", 32)]
    [InlineData("struct C(override let X: Int) : A, B", 23)]
    [InlineData("abstract class C : A { abstract let X: Int }", 37)]
    [InlineData("open class C : A { open let X = 1 }", 29)]
    [InlineData("class C : A { let X: Int = 1 }", 19)]
    [InlineData("struct C : A { var X: Int get() = 1 }", 20)]
    public void Getter_CannotImplementAMethod(string type, int column)
    {
        foreach (var body in new[] { " = 9", "" })
        {
            AssertErrors(
                $"interface A {{ func get_X(): Int{body} }}\ninterface B {{ let X: Int }}\n{type}{Main}",
                $"SILK2330 3:{column}: The getter of 'C.X' cannot implement the method 'A.get_X'; implement it explicitly, as 'override func A.get_X'"
                    + "\n1:20: 'A.get_X' is declared here");
        }
    }

    [Theory]
    [InlineData("func set_X(v: Int) { }")]
    [InlineData("func set_X(v: Int)")]
    public void Setter_CannotImplementAMethod(string method)
        => AssertErrors(
            $"interface A {{ {method} }}\nopen class C : A {{ open var X: Int = 1 }}{Main}",
            "SILK2330 2:29: The setter of 'C.X' cannot implement the method 'A.set_X'; implement it explicitly, as 'override func A.set_X'"
                + "\n1:20: 'A.set_X' is declared here");

    [Theory]
    [InlineData("var X: Int get() = 9", "func get_X(): Int = 1", "getter", "let")]
    [InlineData("let X: Int", "open func get_X(): Int = 1", "getter", "let")]
    [InlineData("var X: Int get() = 9 set(v) { }", "func set_X(v: Int) { }", "setter", "var")]
    [InlineData("var X: Int", "func get_X(): Int = 1; func set_X(v: Int) { }", "getter", "var")]
    public void Method_CannotImplementAnAccessor(string property, string methods, string accessor, string keyword)
    {
        var name = accessor == "getter" ? "get_X" : "set_X";
        AssertErrors(
            $"interface A {{ {property} }}\nopen class C : A {{\n{methods} }}{Main}",
            $"SILK2330 3:{methods.IndexOf(name, StringComparison.Ordinal) + 1}: The method 'C.{name}' cannot implement the {accessor} of 'A.X';"
                + $" implement the property explicitly, as 'override {keyword} A.X'\n1:19: 'A.X' is declared here");
    }

    /// <summary>
    /// The method implements the one of <c>A</c>, so the property of <c>B</c> is left.
    /// </summary>
    [Fact]
    public void MethodThatImplementsAnother_CannotImplementAnAccessorToo()
        => AssertErrors(
            $"interface A {{ func get_X(): Int }}\ninterface B {{ let X: Int }}\nclass C : A, B {{ override func get_X(): Int = 1 }}{Main}",
            "SILK2330 3:32: The method 'C.get_X' cannot implement the getter of 'B.X'; implement the property explicitly, as 'override let B.X'"
                + "\n2:19: 'B.X' is declared here");

    [Fact]
    public void InheritedMember_IsReportedAtTheInterface()
        => AssertErrors(
            $"interface A {{ func get_X(): Int = 9 }}\nopen class Base {{ open let X: Int = 1 }}\nclass C : Base(), A\nclass D : Base(), I\ninterface I : A{Main}",
            "SILK2330 3:19: The getter of 'Base.X' cannot implement the method 'A.get_X'; implement it explicitly, as 'override func A.get_X'"
                + "\n2:28: 'Base.X' is declared here\n1:20: 'A.get_X' is declared here",
            "SILK2330 4:19: The getter of 'Base.X' cannot implement the method 'A.get_X'; implement it explicitly, as 'override func A.get_X'"
                + "\n2:28: 'Base.X' is declared here\n1:20: 'A.get_X' is declared here");

    /// <summary>
    /// The class has the interface only from its base class, so it must list it to implement the member explicitly.
    /// </summary>
    [Theory]
    [InlineData("open class Base : A")]
    [InlineData("abstract class Base : A")]
    public void MemberBelowTheClassWithTheInterface_IsReported(string baseClass)
        => AssertErrors(
            $"interface A {{ func get_X(): Int = 9 }}\n{baseClass}\nclass C : Base() {{ let X: Int = 1 }}{Main}",
            "SILK2330 3:24: The getter of 'C.X' cannot implement the method 'A.get_X'; list 'A' and implement it explicitly, as 'override func A.get_X'"
                + "\n1:20: 'A.get_X' is declared here");

    /// <summary>
    /// The error of the base class stands for its subclasses, and for the missing member. Another missing one is reported.
    /// </summary>
    [Fact]
    public void Subclass_IsNotReportedAgain()
        => AssertErrors(
            $"interface A {{ func get_X(): Int; func F() }}\nabstract class Base : A {{ open let X: Int = 1 }}\nclass C : Base(), A {{ override let X: Int = 2 }}{Main}",
            "SILK2330 2:36: The getter of 'Base.X' cannot implement the method 'A.get_X'; implement it explicitly, as 'override func A.get_X'"
                + "\n1:20: 'A.get_X' is declared here",
            "SILK2198 3:7: 'C' does not implement 'A.F()'");

    /// <summary>
    /// Where the interfaces of a type would need an override, each of them needs an explicit implementation instead.
    /// </summary>
    [Fact]
    public void MethodsOfTwoInterfaces_AreReportedApart()
        => AssertErrors(
            $"interface A {{ func get_X(): Int = 9 }}\ninterface B {{ func get_X(): Int = 8 }}\nclass C : A, B {{ let X: Int = 1 }}{Main}",
            "SILK2330 3:22: The getter of 'C.X' cannot implement the method 'A.get_X'; implement it explicitly, as 'override func A.get_X'"
                + "\n1:20: 'A.get_X' is declared here",
            "SILK2330 3:22: The getter of 'C.X' cannot implement the method 'B.get_X'; implement it explicitly, as 'override func B.get_X'"
                + "\n2:20: 'B.get_X' is declared here");

    [Theory]
    [InlineData("override func get_X(): Int = 8")]
    [InlineData("override func get_X(): Int")]
    public void MethodThatAnInterfaceOverrides_IsReportedOnce(string method)
        => AssertErrors(
            $"interface A {{ func get_X(): Int }}\ninterface I : A {{ {method} }}\nclass C : I {{ let X: Int = 1 }}{Main}",
            "SILK2330 3:19: The getter of 'C.X' cannot implement the method 'A.get_X'; implement it explicitly, as 'override func A.get_X'"
                + "\n1:20: 'A.get_X' is declared here");

    /// <summary>
    /// The interface adds a setter to the property, so an explicit implementation needs one too.
    /// </summary>
    [Fact]
    public void PropertyWithASetterFromAnOverride_IsAdvisedAsAVar()
    {
        const string Interfaces = "interface A { let X: Int }\ninterface I : A { override var X: Int get() = 9 set(v) { } }\n";
        AssertErrors(
            $"{Interfaces}class C : I {{ func get_X(): Int = 1 }}{Main}",
            "SILK2330 3:20: The method 'C.get_X' cannot implement the getter of 'A.X'; implement the property explicitly, as 'override var A.X'"
                + "\n1:19: 'A.X' is declared here");
        AssertNoDiagnostics($"{Interfaces}class C : I {{ func get_X(): Int = 1; override var A.X: Int = 5 }}{Main}");
    }

    /// <summary>
    /// One explicit implementation is for all the members that one member overrides.
    /// </summary>
    [Theory]
    [InlineData("class C : I { let X: Int = 1 }", 19)]
    [InlineData("open class Base : A { open let X: Int = 1 }\nclass C : Base(), I", 32)]
    public void MethodsThatOneOverrides_AreReportedOnce(string types, int column)
        => AssertErrors(
            $"interface A {{ func get_X(): Int }}\ninterface B {{ func get_X(): Int = 2 }}\ninterface I : A, B {{ override func get_X(): Int = 3 }}\n{types}{Main}",
            $"SILK2330 4:{column}: The getter of '{(types.StartsWith("open", StringComparison.Ordinal) ? "Base" : "C")}.X' cannot implement the method 'A.get_X';"
                + " implement it explicitly, as 'override func A.get_X'\n1:20: 'A.get_X' is declared here");

    [Theory]
    [InlineData("class C : A, B { override let X: Int = 1; override func A.get_X(): Int = 9 }")]
    [InlineData("struct C : A, B { override let X: Int = 1; override func A.get_X(): Int = 9 }")]
    [InlineData("class C : A, B { override func get_X(): Int = 1; override let B.X: Int = 9 }")]
    [InlineData("interface I : A { override func A.get_X(): Int = 9 }\nstruct C : I, B { override let X: Int = 1 }")]
    [InlineData("open class Base : A { override func A.get_X(): Int = 9 }\nclass C : Base(), A { let X: Int = 1 }")]
    [InlineData("open class Base : A { override func get_X(): Int = 9 }\nopen class C : Base(), A { open let X: Int = 1 }")]
    [InlineData("interface I : A { let X: Int }")]
    public void MemberWithItsOwnImplementation_IsNotReported(string types)
        => AssertNoDiagnostics($"interface A {{ func get_X(): Int }}\ninterface B {{ let X: Int }}\n{types}{Main}");

    /// <summary>
    /// .NET matches only a public method of exactly the same signature.
    /// </summary>
    [Theory]
    [InlineData("open let X: String = \"\"")]
    [InlineData("protected open let X: Int = 1")]
    [InlineData("private let X: Int = 1")]
    [InlineData("override func get_X(): Int = 1; open func get_X(n: Int): Int = n")]
    public void MemberThatDotNetDoesNotMatch_IsNotReported(string member)
        => AssertNoDiagnostics($"interface A {{ func get_X(): Int = 9 }}\nopen class C : A {{ {member} }}{Main}");

    /// <summary>
    /// A class that cannot use the interface of its base class cannot implement its member explicitly.
    /// </summary>
    [Fact]
    public void InterfaceThatTheClassCannotUse_IsNotAdvised()
        => AssertErrors(
            $"open class O {{\nprivate interface A {{ func get_X(): Int = 1 }}\npublic abstract class D : A }}\nclass C : O.D() {{ let X: Int = 1 }}{Main}",
            "SILK2330 4:23: The getter of 'C.X' cannot implement the method 'O.A.get_X'; give the property another name\n2:28: 'O.A.get_X' is declared here");

    /// <summary>
    /// Under another name, the class would still have no member for the one without a body.
    /// </summary>
    [Fact]
    public void MemberWithoutABodyOfAnInterfaceThatTheClassCannotUse_GetsNoAdvice()
        => AssertErrors(
            $"open class O {{\nprivate interface A {{ func get_X(): Int }}\npublic abstract class D : A }}\nclass C : O.D() {{ let X: Int = 1 }}{Main}",
            "SILK2330 4:23: The getter of 'C.X' cannot implement the method 'O.A.get_X'\n2:28: 'O.A.get_X' is declared here");

    [Fact]
    public void GetterOfAnotherType_LeavesTheMemberMissing()
        => AssertErrors(
            $"interface A {{ func get_X(): Int }}\nclass C : A {{ let X: String = \"\" }}{Main}",
            "SILK2198 2:7: 'C' does not implement 'A.get_X(): Int'");

    /// <summary>
    /// The unknown type may have the member.
    /// </summary>
    [Fact]
    public void TypeWithUnknownSupertypes_IsNotReported()
        => AssertErrors(
            $"interface A {{ func get_X(): Int = 9 }}\nclass C : A, Missing {{ let X: Int = 1 }}{Main}",
            "SILK2014 2:14: The type 'Missing' could not be found");
}
