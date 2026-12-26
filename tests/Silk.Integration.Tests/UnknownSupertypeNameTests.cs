using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Uses of a name alone in a type whose header has an error. A supertype that is not known may have a member of the name, so
/// nothing is reported if what is known about the name does not fit the use. The calls are in <see cref="ClassInheritanceTests"/>.
/// </summary>
public sealed class UnknownSupertypeNameTests
{
    private const string Declarations = """
        class Color { let Name: String = "c"; class Shade(let N: Int) }
        func Count(): Int = 1
        interface Known { let Size: Int }
        """;

    /// <summary>The base class is there, but only <c>open</c> is missing.</summary>
    [Fact]
    public void MemberOfABaseClassThatIsNotOpen_IsNotReported()
        => AssertDiagnostics(
            """
            class Color { let Name: String = "c" }
            class Base { var Color: Color = Color() }
            class Car : Base() { func F() { Print(Color); Color.Name; Color = Color() } }
            func Main() { }
            """,
            "SILK2186 3:13: Class 'Base' is final and cannot be");

    [Theory]
    [InlineData("Print(Color)")]
    [InlineData("Color = Color()")]
    [InlineData("Color.Name")]
    [InlineData("Color.Name.Length")]
    [InlineData("Color.Name = \"d\"")]
    [InlineData("Color.Other")]
    [InlineData("Color.Other()")]
    [InlineData("Color.Shade")]
    [InlineData("Color.Shade()")]
    [InlineData("Color.Shade.Other")]
    [InlineData("Color[0]")]
    [InlineData("Print(\"$Color ${Color.Name}\")")]
    [InlineData("let n = Count + 1")]
    [InlineData("Count = 1")]
    [InlineData("Count += 1")]
    [InlineData("Count.Other")]
    [InlineData("Count.Other()")]
    [InlineData("Print(System)")]
    [InlineData("System = 1")]
    [InlineData("System.Foo")]
    [InlineData("System.Foo()")]
    [InlineData("System.Foo.Bar")]
    [InlineData("System.IO")]
    [InlineData("System.Math")]
    [InlineData("System.Math()")]
    [InlineData("Math.Abs")]
    [InlineData("Math.Abs(\"\")")]
    [InlineData("Math.PI = 3.0")]
    [InlineData("String.Length")]
    [InlineData("Int.TryParse(\"1\", &Color)")]
    [InlineData("Int.TryParse(\"1\", &Color.Name)")]
    [InlineData("Size = 1")]
    [InlineData("Size += 1")]
    public void NameThatAnUnknownSupertypeMayHave_IsNotReported(string statement)
    {
        AssertDiagnostics(
            $"{Declarations}\nclass C : Missing, Known {{ func F() {{ {statement} }} }}\nfunc Main() {{ }}",
            "SILK2014 4:11: The type 'Missing' could not be found");
        AssertDiagnostics(
            $"{Declarations}\nstruct S : Missing, Known {{ func F() {{ {statement} }} }}\nfunc Main() {{ }}",
            "SILK2014 4:12: The type 'Missing' could not be found");
    }

    /// <summary>A local, a parameter and a member that the type itself declares come before what it inherits.</summary>
    [Theory]
    [InlineData("argument = 1", "?")]
    [InlineData("argument.Other", "?")]
    [InlineData("argument.Other = 1", "?")]
    [InlineData("let local = 1; local.Other; local = 2", "?")]
    [InlineData("Own = 2", "?")]
    [InlineData("Own.Other", "?")]
    [InlineData("F", "?")]
    [InlineData("F = 1", "?")]
    [InlineData("Part", "?")]
    [InlineData("Part.Other", "?")]
    [InlineData("Part.Other()", "?")]
    [InlineData("self.Own = 2", "?")]
    public void NameThatTheTypeDeclares_IsReported(string statement, string error)
        => AssertDiagnostics(
            $"open class Missed\nclass C : Missing {{ let Own: Int = 1; class Part\nfunc F(argument: Int) {{\n{statement}\n}} }}\nfunc Main() {{ }}",
            "SILK2014 2:11: The type 'Missing' could not be found",
            error);

    /// <summary>What a known declaration accepts has a known type, whose errors are reported.</summary>
    [Theory]
    [InlineData("Math.PI.Other", "?")]
    [InlineData("Math.Max(1, 2).Other", "?")]
    [InlineData("Size.Other", "?")]
    [InlineData("Math.Other(Main())", "?")]
    [InlineData("Color(Main())", "?")]
    public void ErrorAfterAKnownUse_IsReported(string statement, string error)
        => AssertDiagnostics(
            $"{Declarations}\nclass C : Missing, Known {{ func F() {{\n{statement}\n}} }}\nfunc Main() {{ }}",
            "SILK2014 4:11: The type 'Missing' could not be found",
            error);

    /// <summary>A nested class has the types that the class around it inherits, which only a base class can give it.</summary>
    [Fact]
    public void NameInANestedClass_IsReportedUnlessTheBaseClassIsUnknown()
        => AssertDiagnostics(
            """
            class Color { let Name: String = "c" }
            class A : Missing { class In { func F() { Color.Name; Color.Other() } } }
            class B : System.IO.StringWriter(), Missing { class In { func F() { Color.Name } } }
            func Main() { }
            """,
            "?");

    /// <summary>Before there is an object, only a static member of a base class can be meant.</summary>
    [Fact]
    public void NameBeforeTheObjectExists_IsReportedUnlessTheBaseClassIsUnknown()
        => AssertDiagnostics(
            """
            class Color { let Name: String = "c" }
            class A : Missing { init(n: Int) { }; init() : self(Color.Name) { }; init(s: String = Color.Name) { } }
            class B : Missing(Color.Name)
            struct S : Missing { init(n: Int) { }; init() : self(Color.Name) { } }
            func Main() { }
            """,
            "?");

    /// <summary>The name <c>field</c> in an accessor is the backing field.</summary>
    [Fact]
    public void BackingField_IsReported()
        => AssertDiagnostics(
            "class C : Missing { var P: Int = 1\nget() { field.Other; return field } }\nfunc Main() { }",
            "?");
}
