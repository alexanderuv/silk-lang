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
    public void MemberOfABaseClass_Disagrees(
        string baseClass, string @interface, string firstAt, string first, string secondAt, string second, string name, string reason) => AssertErrors(
        $"open {baseClass}\n{@interface}\nabstract class C : X(), A\nfunc Main() {{ }}",
        $"SILK2377 3:16: 'C' leaves out '{name}', but '{first}' and '{second}' {reason}\n{firstAt}: '{first}' is declared here\n{secondAt}: '{second}' is declared here");

    /// <summary>
    /// A type can't have members of two kinds with one name, nor a method like the accessor of a property. The error says which one to
    /// implement explicitly, and then nothing is wrong.
    /// </summary>
    [Theory]
    [InlineData("interface A { func P(): Any }; public interface B { let P: Any }", "A, B", "A.P", "B.P", "func A.P(): Any")]
    [InlineData("interface A { func P(): Any }; public interface B0 { let P: Any }; public abstract class B : B0", "B(), A", "A.P", "B.P", "func A.P(): Any")]
    [InlineData("interface A { let P: Any }; public open class B { func P(): Any = 1 }", "B(), A", "A.P", "B.P", "let A.P: Any")]
    [InlineData("interface A { func P(): Any }; public open class B { public class P }", "B(), A", "A.P", "B.P", "func A.P(): Any")]
    [InlineData("interface A { func get_P(): Any }; public interface B { let P: Any }", "A, B", "A.get_P", "B.P", "func A.get_P(): Any")]
    [InlineData("interface A { func set_P(v: Int): Int }; public interface B0 { var P: Int }; public abstract class B : B0", "B(), A", "A.set_P", "B.P", "func A.set_P(v: Int): Int")]
    [InlineData("interface A { let P: Int }; public interface B0 { func get_P(): Any }; public abstract class B : B0", "B(), A", "A.P", "B.get_P", "let A.P: Int")]
    [InlineData("interface A { let P: Any }; public abstract class B { abstract func get_P(): Any }", "B(), A", "A.P", "B.get_P", "let A.P: Any")]
    public void MembersThatNoClassHasBoth_AreReported(string types, string header, string first, string second, string implementation)
    {
        types = $"public {types}\n";
        var reported = $"abstract class C : {header}\nabstract class D : C()\nfunc Main() {{ }}";
        var settled = $"abstract class C : {header} {{ override {implementation} = 1 }}\nabstract class D : C()\nfunc Main() {{ }}";
        using var library = new SilkLibrary("Lib", $"{types}func Main() {{ }}");
        var core = TestReferences.LoadCore(library.Options);

        var code = implementation[..implementation.AsSpan().IndexOfAny('(', ':')];
        var expected = $"'C' leaves out '{first[2..]}', but '{first}' and '{second}' can't both be members of the class; implement it explicitly, as 'override {code}'";
        Assert.Equal(expected, Assert.Single(Bind(types + reported).Program.Diagnostics).Message);
        Assert.Equal(expected, Assert.Single(Bind(reported, core).Program.Diagnostics).Message);
        Assert.Empty(Bind(types + settled).Program.Diagnostics);
        Assert.Empty(Bind(settled, core).Program.Diagnostics);
    }

    /// <summary>Overloads, or the two accessors of a property, are in the way of the same member. That is one mistake.</summary>
    [Theory]
    [InlineData("func P(): Any; func P(a: Int): Any", "let P: Any", "A.P", "B.P", "func A.P")]
    [InlineData("let P: Any", "func P(): Any; func P(a: Int): Any", "A.P", "B.P", "let A.P")]
    [InlineData("var P: Int", "func get_P(): Int; func set_P(value: Int)", "A.P", "B.get_P", "var A.P")]
    [InlineData("func get_P(): Int; func set_P(value: Int)", "var P: Int", "A.get_P", "B.P", "func A.get_P")]
    public void SeveralMembersInTheWayOfOne_AreReportedOnce(string members, string others, string first, string second, string implementation)
    {
        var program = Bind($"interface A {{ {members} }}\ninterface B {{ {others} }}\nabstract class C : A, B\nclass D : C()\nfunc Main() {{ }}").Program;
        Assert.Equal(
            $"'C' leaves out '{first[2..]}', but '{first}' and '{second}' can't both be members of the class; implement it explicitly, as 'override {implementation}'",
            Assert.Single(program.Diagnostics).Message);
    }

    /// <summary>
    /// The error names the explicit implementation that has the body. No public member can show a type that is less visible, so each interface
    /// member is implemented explicitly.
    /// </summary>
    [Fact]
    public void Error_NamesTheBodyAndAWayOutThatWorks() => AssertErrors(
        """
        interface I { func F(): Any }
        interface A : I { override func I.F(): Any = 1 }
        interface B { func F(): Any }
        abstract class C : A, B
        class Secret
        interface G { func F(a: Secret) }
        interface H { func F(b: Secret) }
        public abstract class D : G, H
        func Main() { }
        """,
        """
        SILK2377 4:16: 'C' leaves out 'F', but 'B.F' and 'A.I.F' don't both have a body; declare it 'abstract override' or implement it
        3:20: 'B.F' is declared here
        2:35: 'A.I.F' is declared here
        """,
        """
        SILK2377 8:23: 'D' leaves out 'F', but 'G.F' and 'H.F' name their parameters differently; implement each explicitly, as 'override func G.F'
        6:20: 'G.F' is declared here
        7:20: 'H.F' is declared here
        """);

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
        interface J { func F(): Any = 1 }
        abstract class D : B(), J { func T() { super.F() } }
        func Main() { }
        """,
        """
        SILK2198 3:7: 'C' does not implement 'B.F(): Any' and 'B.P: Int'
        3:7: 'B' leaves 'I.F' and 'I.P' to its subclasses, which must override 'B.F' and 'B.P'
        """,
        """
        SILK2234 3:34: Cannot call 'B.F' with 'super' because it is abstract
        3:34: 'B' leaves 'I.F' to its subclasses, which must override 'B.F'
        """,
        """
        SILK2234 5:46: Cannot call 'B.F' with 'super' because it is abstract
        5:46: 'B' leaves 'I.F' to its subclasses, which must override 'B.F'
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
