using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Uses of a name alone in a type whose header has an error. A supertype that is not known may have a member of the name. Nothing is
/// reported about a member that the type inherits then, nor if something further out does not fit the use. The calls are in <see cref="ClassInheritanceTests"/>.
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
            "SILK2186 3:13: Class 'Base' is final and cannot be extended; declare it 'open' to allow subclasses");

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
    [InlineData("Int.Parse = 1")]
    [InlineData("Color.init(1)")]
    [InlineData("Int.TryParse(\"1\", &Size)")]
    [InlineData("Double.TryParse(\"1\", &Math.PI)")]
    [InlineData("Int.TryParse(\"1\", &Math.Abs)")]
    [InlineData("Int.TryParse(\"1\", &System.Environment.ExitCode)")]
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
    [InlineData("Size.Other")]
    public void NameThatAnUnknownSupertypeMayHave_IsNotReported(string statement)
    {
        AssertDiagnostics(
            $"{Declarations}\nclass C : Missing, Known {{ func F() {{ {statement} }} }}\nfunc Main() {{ }}",
            "SILK2014 4:11: The type 'Missing' could not be found");
        AssertDiagnostics(
            $"{Declarations}\nstruct S : Missing, Known {{ func F() {{ {statement} }} }}\nfunc Main() {{ }}",
            "SILK2014 4:12: The type 'Missing' could not be found");
    }

    [Fact]
    public void NameWithAnErrorOfItsOwn_IsNotReported()
        => AssertDiagnostics(
            """
            import System.Threading
            import System.Timers
            class C(n: Int) : Missing() { func F() { Timer.Other; Timer.Other(); Timer = 1; Print(n) } }
            func Main() { }
            """,
            "SILK2014 3:19: The type 'Missing' could not be found");

    /// <summary>A local, a parameter and a member that the type itself declares come before what it inherits.</summary>
    [Theory]
    [InlineData("argument = 1", "SILK2023 4:1: Cannot assign to 'argument' because it is a parameter; copy it into a 'var' first")]
    [InlineData("argument.Other", "SILK2065 4:10: The type 'Int' has no member named 'Other'")]
    [InlineData("argument.Other = 1", "SILK2065 4:10: The type 'Int' has no member named 'Other'")]
    [InlineData("Own = 2", "SILK2022 4:1: Cannot assign to 'Own' because it is declared with 'let'; declare it with 'var' to allow changes")]
    [InlineData("Own.Other", "SILK2065 4:5: The type 'Int' has no member named 'Other'")]
    [InlineData("F", "SILK2084 4:1: 'C.F' is a method and must be called")]
    [InlineData("F = 1", "SILK2024 4:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("Part", "SILK2064 4:1: 'Part' is a type and cannot be used as a value")]
    [InlineData("Part.Other", "SILK2065 4:6: The type 'Part' has no member named 'Other'")]
    [InlineData("Part.Other()", "SILK2065 4:6: The type 'Part' has no member named 'Other'")]
    public void NameThatTheTypeDeclares_IsReported(string statement, string error)
        => AssertDiagnostics(
            $"\nclass C : Missing {{ let Own: Int = 1; class Part\nfunc F(argument: Int) {{\n{statement}\n}} }}\nfunc Main() {{ }}",
            "SILK2014 2:11: The type 'Missing' could not be found",
            error);

    /// <summary>What is found further out and fits its use has a known type, whose errors are reported.</summary>
    [Theory]
    [InlineData("Math.PI.CompareTo = 1", "SILK2024 5:1: Only a variable, field, property, subscript or array element can be assigned, incremented or decremented")]
    [InlineData("Int.TryParse(\"1\", &System.Environment.NewLine.Length)", "SILK2093 5:20: '&' needs a variable, and a property is not one")]
    [InlineData("Math.PI.Other", "SILK2065 5:9: The type 'Double' has no member named 'Other'")]
    [InlineData("Math.Max(1, 2).Other", "SILK2065 5:16: The type 'Int' has no member named 'Other'")]
    [InlineData("Math.Other(Main())", "SILK2016 5:12: An expression of type 'Unit' does not produce a value")]
    [InlineData("Color(Main())", "SILK2016 5:7: An expression of type 'Unit' does not produce a value")]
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
            "SILK2014 2:11: The type 'Missing' could not be found",
            "SILK2014 3:37: The type 'Missing' could not be found",
            "SILK2067 3:75: 'Color.Name' is not static; use it through a value of type 'Color'");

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
            "SILK2014 2:11: The type 'Missing' could not be found",
            "SILK2014 3:11: The type 'Missing' could not be found",
            "SILK2014 4:12: The type 'Missing' could not be found",
            "SILK2067 4:60: 'Color.Name' is not static; use it through a value of type 'Color'");

    /// <summary>What the nested class inherits from a known class comes before what the class around it may have.</summary>
    [Fact]
    public void InheritedMemberInANestedClassWithAKnownBaseClass_IsReported()
        => AssertDiagnostics(
            """
            open class B { let Size: Int = 1; func Get(): Int = 1 }
            class A : Missing { class In : B() { func F() {
            Size = 2
            Get
            } } }
            func Main() { }
            """,
            "SILK2014 2:11: The type 'Missing' could not be found",
            "SILK2022 3:1: Cannot assign to 'Size' because it is declared with 'let'; declare it with 'var' to allow changes",
            "SILK2084 4:1: 'B.Get' is a method and must be called");

    /// <summary>The name <c>field</c> in an accessor is the backing field.</summary>
    [Fact]
    public void BackingField_IsReported()
        => AssertDiagnostics(
            "class C : Missing { var P: Int = 1\nget() { field.Other; return field } }\nfunc Main() { }",
            "SILK2014 1:11: The type 'Missing' could not be found",
            "SILK2065 2:15: The type 'Int' has no member named 'Other'");
}
