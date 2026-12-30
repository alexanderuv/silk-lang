using Silk.Compiler.Symbols;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The abstract members that an abstract class has for the members of its interfaces that it leaves out, and the error where the
/// declarations disagree.
/// </summary>
public sealed class BinderLeftOutMemberTests
{
    private const string Interfaces = """
        public interface I { func F(): Any }
        public interface Q { func F(): Any }
        public interface D : I { override func F(): Any = 1 }

        """;

    [Theory]
    [InlineData("public abstract class C : I", "F(): Any")]
    [InlineData("abstract class C : I", "F(): Any")]
    [InlineData("public abstract class C : I, Q", "F(): Any")]
    [InlineData("public abstract class B : I; public abstract class C : B()", "")]
    [InlineData("public abstract class B : I; public abstract class C : B(), Q", "")]
    [InlineData("public abstract class C : D", "")]
    [InlineData("public abstract class C : I { override func F(): Any = 1 }", "")]
    [InlineData("public abstract class C : I { override func I.F(): Any = 1 }", "")]
    [InlineData("public abstract class B : I { override func I.F(): Any = 1 }; public abstract class C : B(), Q", "F(): Any")]
    public void AbstractClass_HasOneMemberForThoseThatNoBaseClassHas(string classes, string expected)
    {
        var type = Assert.Single(AssertNoDiagnostics($"{Interfaces}{classes}\nfunc Main() {{ }}").Classes, static type => type.Name == "C");
        Assert.Equal(expected, string.Join(' ', type.Methods.Where(static method => method.DeclaredAt is null).Select(static method => $"{method.Name}(): {method.ReturnType.Name}")));
    }

    /// <summary>
    /// The class is reported once for each member, with the reason and the way out, and neither its subclasses nor the uses of the member are.
    /// </summary>
    [Theory]
    [InlineData("func F(n: Int): Any", "func F(m: Int): Any", "name their parameters differently")]
    [InlineData("func F(n: Int): Any", "func F(n: Int): Any?", "have different types")]
    [InlineData("func F(n: Int): Any", "func F(n: Int): String", "have different types")]
    [InlineData("func F(n: Int): Any", "func F(n: Int): Any = 1", "don't both have a body")]
    [InlineData("func F(n: Int): Any", "func F(n: Int) = 1", "don't both have a body")]
    [InlineData("let F: Any", "var F: Any", "don't both have a public setter")]
    public void DeclarationsThatDisagree_AreReportedOnce(string first, string second, string reason)
    {
        var use = first.StartsWith("func", StringComparison.Ordinal) ? "F(1)" : "F";
        AssertErrors(
            $$"""
            interface A { {{first}} }
            interface B { {{second}} }
            abstract class C : A, B { func T() { Print({{use}}) } }
            class D : C() { func U() { Print(super.{{use}}) } }
            abstract class E : C(), A
            func Main() { }
            """,
            $"""
            SILK2377 3:16: 'C' leaves out 'F', but 'A.F' and 'B.F' {reason}; declare it 'abstract override' or implement it
            1:{first.IndexOf('F') + 15}: 'A.F' is declared here
            2:{second.IndexOf('F') + 15}: 'B.F' is declared here
            """);
    }

    /// <summary>The member of a base class is one of the declarations. Where no member can be for all, the error names the other way out.</summary>
    [Theory]
    [InlineData("class X { let P: Int = 1 }", "interface A { var P: Int }", "1:20", "X.P", "2:19", "A.P", "P", "don't both have a public setter; implement it explicitly, as 'override var A.P'")]
    [InlineData("class X { let P = 1 }", "interface A { let P: String }", "1:20", "X.P", "2:19", "A.P", "P", "have different types; implement it explicitly, as 'override let A.P'")]
    [InlineData("class X { open func P(): Any = 1 }", "interface A { func P(): String }", "1:26", "X.P", "2:20", "A.P", "P", "have different types; declare it 'abstract override' or implement it")]
    [InlineData("class X; interface B { let P: Any }", "interface A { func get_P(): Any }", "2:20", "A.get_P", "1:33", "B.P", "get_P", "are the same method in .NET; implement each explicitly, as 'override func A.get_P'")]
    public void MemberOfABaseClassOrOfTheOtherKind_Disagrees(
        string baseClass, string @interface, string firstAt, string first, string secondAt, string second, string name, string reason) => AssertErrors(
        $"open {baseClass}\n{@interface}\nabstract class C : X(), A{(baseClass.Contains("interface B", StringComparison.Ordinal) ? ", B" : "")}\nfunc Main() {{ }}",
        $"SILK2377 3:16: 'C' leaves out '{name}', but '{first}' and '{second}' {reason}\n{firstAt}: '{first}' is declared here\n{secondAt}: '{second}' is declared here");

    /// <summary>Both are members of the class, so a call that fits both is ambiguous, although one interface extends the other.</summary>
    [Fact]
    public void OverloadsOfAnExtendingInterface_AreOverloadsOfTheClass() => AssertErrors(
        """
        interface I { func F(a: Any, b: String) }
        interface L : I { func F(a: String, b: Any) }
        abstract class C : L
        func Use(c: C, l: L) { c.F("", ""); l.F("", "") }
        func Main() { }
        """,
        """
        SILK2056 4:26: The call to 'C.F' is ambiguous between 2 overloads
        4:26: Candidate: C.F(a: String, b: Any)
        4:26: Candidate: C.F(a: Any, b: String)
        """);

    /// <summary>The errors name the member of the class, whose declaration does not mention it, and say where it comes from.</summary>
    [Fact]
    public void ErrorsBelowTheClass_SayWhereTheMemberComesFrom() => AssertErrors(
        """
        interface I { func F(): Any; let P: Int }
        abstract class B : I
        class C : B() { func T() { super.F() } }
        func Main() { }
        """,
        """
        SILK2198 3:7: 'C' does not implement 'B.F(): Any' and 'B.P: Int'
        3:7: 'B' leaves 'I.F' and 'I.P' to its subclasses, which must override 'B.F' and 'B.P'
        """,
        """
        SILK2234 3:34: Cannot call 'B.F' with 'super' because it is abstract
        3:34: 'B' leaves 'I.F' to its subclasses, which must override 'B.F'
        """);

    /// <summary>A library has the member too, so the errors are those of one program.</summary>
    [Theory]
    [InlineData("class C : B()", "SILK2198 'C' does not implement 'B.F(): Any'")]
    [InlineData("class C : B() { func F(): Any = 1 }", "SILK2122 'F' must be marked 'override' because it overrides 'B.F'")]
    [InlineData("class C : B() { override func F(): Any = 1 }", "")]
    public void ClassOfALibrary_HasTheMember(string type, string expected)
    {
        using var library = new SilkLibrary("Lib", $"{Interfaces}public abstract class B : I\nfunc Main() {{ }}");
        var (program, _) = Bind($"{type}\nfunc Main() {{ }}", TestReferences.LoadCore(library.Options));

        Assert.Equal(expected, string.Join('\n', program.Diagnostics.Select(static diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Message}")));
        Assert.Equal(["I"], Assert.Single(program.Classes).AllInterfaces.Select(static inherited => inherited.Name));
    }
}
