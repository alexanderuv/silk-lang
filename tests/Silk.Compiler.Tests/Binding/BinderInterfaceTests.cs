using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The interfaces that the program declares, what a header can list, and how a class implements the members of its
/// interfaces.
/// </summary>
public sealed class BinderInterfaceTests
{
    private const string Main = "\nfunc Main() { }";
    private const string Returns = "an override returns the same type or a reference type that is a subtype of it";

    // ---- What a header lists ----

    [Theory]
    [InlineData("class C : I, J")]
    [InlineData("class C : I, B(1), J")]
    [InlineData("class C : B(1), J, I")]
    [InlineData("abstract class C : I")]
    [InlineData("interface C : J, I")]
    [InlineData("interface C : I { func F() }")]
    [InlineData("class Outer { interface C : I; class D : C }")]
    [InlineData("class C : C.D { interface D }")]
    public void Header_CanListInterfacesInAnyOrder(string declaration)
        => AssertNoDiagnostics($"{declaration}\ninterface I; interface J : I\nopen class B(n: Int){Main}");

    [Theory]
    [InlineData("class C : I, I", "SILK2220 1:14: Interface 'I' is listed more than once")]
    [InlineData("class C : I, J, I, I", "SILK2220 1:17: Interface 'I' is listed more than once", "SILK2220 1:20: Interface 'I' is listed more than once")]
    [InlineData("interface C : I, I", "SILK2220 1:18: Interface 'I' is listed more than once")]
    [InlineData("class C : I()", "SILK2222 1:12: Interface 'I' has no constructor; remove the parentheses")]
    [InlineData("class C : I(1), B(1)", "SILK2222 1:12: Interface 'I' has no constructor; remove the parentheses")]
    [InlineData("interface C : I()", "SILK2222 1:16: Interface 'I' has no constructor; remove the parentheses")]
    [InlineData("class C : B(1), I, B(2)", "SILK2188 1:20: Class 'C' can have only one base class; it already extends 'B'")]
    [InlineData("struct C : B", "SILK2221 1:12: 'C' can list only interfaces, and 'B' is not an interface")]
    [InlineData("struct C : Any", "SILK2221 1:12: 'C' can list only interfaces, and 'Any' is not an interface")]
    [InlineData("struct C : Missing", "SILK2014 1:12: The type 'Missing' could not be found")]
    [InlineData("struct C : I")]
    [InlineData("struct C : I, J, I", "SILK2220 1:18: Interface 'I' is listed more than once")]
    [InlineData("struct C : I()", "SILK2111 1:13: A struct can list only interfaces after ':'; remove the parentheses")]
    [InlineData("struct C : IDisposable", "SILK2198 1:8: 'C' does not implement 'IDisposable.Dispose()'")]
    [InlineData("struct C : System.ComponentModel.INotifyPropertyChanged", "SILK2226 1:12: 'C' cannot implement 'INotifyPropertyChanged.PropertyChanged' because Silk cannot declare events yet")]
    [InlineData("interface C : B", "SILK2221 1:15: 'C' can list only interfaces, and 'B' is not an interface")]
    [InlineData("interface C : B(1)", "SILK2221 1:15: 'C' can list only interfaces, and 'B' is not an interface")]
    [InlineData("interface C : Any", "SILK2221 1:15: 'C' can list only interfaces, and 'Any' is not an interface")]
    [InlineData("interface C : Int", "SILK2221 1:15: 'C' can list only interfaces, and 'Int' is not an interface")]
    [InlineData("interface C : Missing", "SILK2014 1:15: The type 'Missing' could not be found")]
    [InlineData("class C : Missing", "SILK2014 1:11: The type 'Missing' could not be found")]
    [InlineData("class C : IDisposable", "SILK2198 1:7: 'C' does not implement 'IDisposable.Dispose()'")]
    [InlineData("class C : System.ComponentModel.INotifyPropertyChanged", "SILK2226 1:11: 'C' cannot implement 'INotifyPropertyChanged.PropertyChanged' because Silk cannot declare events yet")]
    [InlineData("abstract class C : IDisposable")]
    [InlineData("interface C : IDisposable")]
    [InlineData("interface C : IDisposable, IDisposable", "SILK2220 1:28: Interface 'IDisposable' is listed more than once")]
    [InlineData("interface C : IDisposable()", "SILK2222 1:26: Interface 'IDisposable' has no constructor; remove the parentheses")]
    [InlineData("interface C : System.ComponentModel.INotifyPropertyChanged", "SILK2226 1:15: 'C' cannot implement 'INotifyPropertyChanged.PropertyChanged' because Silk cannot declare events yet")]
    [InlineData("interface C : I where I : J", "SILK2015 1:17: A constraint on an interface is not yet supported by the compiler")]
    [InlineData("interface C<T> : I", "SILK2015 1:12: A generic interface is not yet supported by the compiler")]
    public void HeaderThatListsAWrongType_IsReportedOnce(string declaration, params string[] errors)
        => AssertErrors($"{declaration}\ninterface I; interface J\nopen class B(n: Int){Main}", errors);

    /// <summary>
    /// A cycle is reported at every interface that is on it, and not at one that only leads to it.
    /// </summary>
    [Fact]
    public void InterfaceThatExtendsItself_IsReportedAtEachTypeOfTheCycle()
        => AssertErrors(
            $$"""
            interface A : Fine, A
            interface B : C
            interface C : D
            interface D : B
            interface Leads : B { func F(l: Leads, b: B) }
            interface Fine
            class Uses : Leads { override func F(l: Leads, b: B) { b.Unknown() } }{{Main}}
            """,
            "SILK2189 1:21: The base types of 'A' lead back to 'A'",
            "SILK2189 2:15: The base types of 'B' lead back to 'B'",
            "SILK2189 3:15: The base types of 'C' lead back to 'C'",
            "SILK2189 4:15: The base types of 'D' lead back to 'D'");

    /// <summary>
    /// What a type extends is as visible as the type, but what a class only implements need not be.
    /// </summary>
    [Theory]
    [InlineData("public interface A : Hidden", "SILK2187 1:22: Cannot extend 'Hidden' because it is less visible than 'A'")]
    [InlineData("public class A : Hidden")]
    [InlineData("interface A : Hidden")]
    [InlineData("public class A { private interface P; interface Q : P }", "SILK2187 1:53: Cannot extend 'P' because it is less visible than 'Q'")]
    public void InterfaceThatIsLessVisible_CanBeImplemented_ButNotExtended(string declaration, params string[] errors)
        => AssertErrors($"{declaration}\ninternal interface Hidden{Main}", errors);

    [Theory]
    [InlineData("I", "func F(): Hidden", "2:11: 'F'")]
    [InlineData("I", "let P: Hidden", "2:8: 'P'")]
    [InlineData("I : J", "override func F(): Hidden", "2:20: 'F'")]
    [InlineData("I : J", "override let P: Hidden", "2:17: 'P'")]
    public void MemberThatShowsALessVisibleType_IsAnError(string type, string member, string at)
        => AssertErrors(
            $"public interface {type} {{\n{member} }}\ninternal class Hidden\npublic interface J {{ func F(): Any; let P: Any }}{Main}",
            $"SILK2160 {at} is 'public' but shows the type 'Hidden', which is 'internal'");

    // ---- What an interface can contain ----

    [Theory]
    [InlineData("init(n: Int) { }", "SILK2224 2:1: An interface cannot have a constructor")]
    [InlineData("init { }", "SILK2224 2:1: An interface cannot have an 'init' block")]
    [InlineData("let P: Int = 1", "SILK2224 2:14: An interface cannot have a property initializer")]
    [InlineData("let P = 1", "SILK2224 2:9: An interface cannot have a property initializer")]
    [InlineData("var P: Int get() = field", "SILK2224 2:20: An interface cannot have a backing field")]
    [InlineData("var P: Int get() = 1 set(v) { Print(field); field = v }", "SILK2224 2:37: An interface cannot have a backing field")]
    [InlineData("class P", "SILK2224 2:7: An interface cannot have a nested type")]
    [InlineData("interface P { func F(): Missing }", "SILK2224 2:11: An interface cannot have a nested type")]
    [InlineData("enum P { A }", "SILK2224 2:6: An interface cannot have a nested type")]
    [InlineData("let P", "SILK2130 2:5: Property 'P' must have a type annotation because it has no initializer")]
    [InlineData("let P: Unit", "SILK2133 2:5: Property 'P' cannot have type 'Unit'")]
    [InlineData("let P: Int\nset", "SILK2135 3:1: A 'let' property cannot have a setter; declare 'P' with 'var'")]
    [InlineData("func ToString(): String", "SILK2129 2:6: 'ToString' would hide the inherited method 'Any.ToString'")]
    [InlineData("func Finalize()", "SILK2129 2:6: 'Finalize' would hide the inherited method 'Any.Finalize'")]
    [InlineData("let GetType: Int", "SILK2121 2:5: A property cannot be named 'GetType', because every interface has a member with that name")]
    [InlineData("func I()", "SILK2102 2:6: A member cannot have the name of its type, 'I'")]
    [InlineData("let P: Int get() = 1", "SILK2134 2:1: Property 'P' is computed and must be declared with 'var'")]
    [InlineData("let P: Int get() = field", "SILK2224 2:20: An interface cannot have a backing field")]
    [InlineData("var P: Int get() = 1 set", "SILK2266 2:5: Default property 'P' needs a body for every accessor")]
    [InlineData("var P: Int get set(v) { }", "SILK2266 2:5: Default property 'P' needs a body for every accessor")]
    [InlineData("private var P: Int get() = 1 set", "SILK2266 2:13: Default property 'P' needs a body for every accessor")]
    [InlineData("private func P()", "SILK2265 2:14: A 'private' interface member must have a body")]
    [InlineData("private func P(): Int", "SILK2265 2:14: A 'private' interface member must have a body")]
    [InlineData("private let P: Int", "SILK2265 2:13: A 'private' interface member must have a body")]
    [InlineData("private var P: Int", "SILK2265 2:13: A 'private' interface member must have a body")]
    [InlineData("private let P: Int = 1", "SILK2224 2:22: An interface cannot have a property initializer")]
    [InlineData("func P(n: Int = \"\")", "SILK2051 2:17: Default value of parameter 'n' of 'I.P': cannot convert type 'String' to 'Int'")]
    [InlineData("func P(): Int { }", "SILK2010 2:6: Function 'I.P' must return a value of type 'Int'")]
    [InlineData("func P() { self = self }", "SILK2128 2:12: Cannot assign to 'self' in an interface")]
    [InlineData("subscript(i: Int): Int { get }", "SILK2015 2:1: A subscript is not yet supported by the compiler")]
    [InlineData("func P<T>(t: T)", "SILK2015 2:7: A generic method is not yet supported by the compiler")]
    public void PartThatAnInterfaceCannotHave_IsReportedOnce(string member, string error)
        => AssertErrors($"interface I {{\n{member} }}{Main}", error);

    [Theory]
    [InlineData("let P: Int = 1", "SILK2224 2:14: An interface cannot have a property initializer")]
    [InlineData("let P = 1", "SILK2224 2:9: An interface cannot have a property initializer")]
    [InlineData("var P: Int get() = field", "SILK2224 2:20: An interface cannot have a backing field")]
    [InlineData("let P: Unknown", "SILK2014 2:8: The type 'Unknown' could not be found")]
    [InlineData("var P: Int get() = 1 set", "SILK2266 2:5: Default property 'P' needs a body for every accessor")]
    public void MemberWithAWrongPart_IsNotReportedAtItsUses(string member, string error)
        => AssertErrors($"interface I {{\n{member} }}\nfunc Use(i: I): Int = i.P{Main}", error);

    [Fact]
    public void PrimaryConstructorOfAnInterface_IsReportedOnce()
        => AssertErrors(
            $"interface I(let P: Missing, n: Int) {{ func F(): Int }}\nfunc Use(i: I): Int {{ i.P.Q; return i.F() }}{Main}",
            "SILK2224 1:12: An interface cannot have a primary constructor");

    [Theory]
    [InlineData("open func P()", "SILK2109 2:1: 'open' does not apply to an interface member")]
    [InlineData("final func P()", "SILK2109 2:1: 'final' does not apply to an interface member")]
    [InlineData("abstract func P()", "SILK2109 2:1: 'abstract' does not apply to an interface member")]
    [InlineData("internal func P()", "SILK2109 2:1: 'internal' does not apply to an interface member")]
    [InlineData("protected func P()", "SILK2112 2:1: 'protected' applies only to members of a class")]
    [InlineData("mutating func P()", "SILK2061 2:1: 'mutating' applies only to struct members")]
    [InlineData("open let P: Int", "SILK2109 2:1: 'open' does not apply to an interface member")]
    [InlineData("abstract let P: Int", "SILK2109 2:1: 'abstract' does not apply to an interface member")]
    [InlineData("internal let P: Int", "SILK2109 2:1: 'internal' does not apply to an interface member")]
    [InlineData("protected let P: Int", "SILK2112 2:1: 'protected' applies only to members of a class")]
    [InlineData("var P: Int\nprivate set", "SILK2109 3:1: 'private' does not apply to an interface member")]
    [InlineData("var P: Int\ninternal set", "SILK2109 3:1: 'internal' does not apply to an interface member")]
    [InlineData("var P: Int\npublic set", "SILK2109 3:1: 'public' does not apply to an interface member")]
    [InlineData("var P: Int\nprotected set", "SILK2112 3:1: 'protected' applies only to members of a class")]
    [InlineData("var P: Int\nmutating set", "SILK2061 3:1: 'mutating' applies only to struct members")]
    [InlineData("override func P()", "SILK2124 2:15: 'P' overrides nothing; no base type of 'I' has a member named 'P'")]
    [InlineData("override let P: Int", "SILK2124 2:14: 'P' overrides nothing; no base type of 'I' has a member named 'P'")]
    [InlineData("public func P()")]
    [InlineData("public var P: Int\nget\nset")]
    public void ModifierOfAnInterfaceMember_IsCheckedOnce(string member, params string[] errors)
        => AssertErrors($"interface I {{\n{member} }}{Main}", errors);

    [Theory]
    [InlineData("open", "SILK2109 1:1: 'open' does not apply to an interface")]
    [InlineData("final", "SILK2109 1:1: 'final' does not apply to an interface")]
    [InlineData("abstract", "SILK2109 1:1: 'abstract' does not apply to an interface")]
    [InlineData("override", "SILK2109 1:1: 'override' does not apply to an interface")]
    [InlineData("private")]
    [InlineData("protected", "SILK2112 1:1: 'protected' applies only to members of a class")]
    [InlineData("sealed", "SILK2015 1:1: The modifier 'sealed' is not yet supported by the compiler")]
    public void ModifierOfAnInterface_IsCheckedOnce(string modifier, params string[] errors)
        => AssertErrors($"{modifier} interface I{Main}", errors);

    [Fact]
    public void Interface_CannotBeCreated()
        => AssertErrors(
            "interface Shape\nclass Outer { interface Inner }\nfunc Main() {\nShape()\nOuter.Inner(1) }",
            "SILK2075 4:1: Cannot create 'Shape' because it is an interface",
            "SILK2075 5:7: Cannot create 'Inner' because it is an interface");

    /// <summary>
    /// A member of an interface that it also inherits needs <c>override</c>, and one with <c>override</c> an inherited one that
    /// it fits.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int", "SILK2122 3:6: 'F' must be marked 'override' because it overrides 'I.F'\n2:6: 'I.F' is declared here")]
    [InlineData("let P: Int", "SILK2122 3:5: 'P' must be marked 'override' because it overrides 'I.P'\n2:20: 'I.P' is declared here")]
    [InlineData("override func F(): Int")]
    [InlineData("public override func F(): Int = 1")]
    [InlineData("override func F() = 1")]
    [InlineData("override let P: Int")]
    [InlineData("override var P: Int")]
    [InlineData("override var P: Int get() = 1 set(v) { }")]
    [InlineData("override func F(): String", $"SILK2126 3:20: 'F' returns 'String', but 'I.F' returns 'Int'; {Returns}\n2:6: 'I.F' is declared here")]
    [InlineData("override func F() = \"\"", $"SILK2126 3:15: 'F' returns 'String', but 'I.F' returns 'Int'; {Returns}\n2:6: 'I.F' is declared here")]
    [InlineData("override let P: Any", $"SILK2126 3:17: 'P' returns 'Any', but 'I.P' returns 'Int'; {Returns}\n2:20: 'I.P' is declared here")]
    [InlineData("private override func F(): Int = 1", "SILK2163 3:1: 'F' must be 'public' like 'I.F'\n2:6: 'I.F' is declared here")]
    [InlineData("private override func F(): Int", "SILK2163 3:1: 'F' must be 'public' like 'I.F'\n2:6: 'I.F' is declared here")]
    [InlineData("override func F(n: Int): Int", "SILK2125 3:15: 'F(Int)' overrides nothing; 'I' declares 'F()'\n2:6: 'I.F' is declared here")]
    [InlineData("let F: Int", "SILK2129 3:5: 'F' would hide the inherited method 'I.F'\n2:6: 'I.F' is declared here")]
    [InlineData("func P(): Int", "SILK2129 3:6: 'P' would hide the inherited property 'I.P'\n2:20: 'I.P' is declared here")]
    [InlineData("func F(n: Int): Int")]
    public void MemberThatAnInterfaceInherits_IsNotDeclaredAgain(string member, params string[] errors)
        => AssertErrors($"interface I {{\nfunc F(): Int; let P: Int }}; interface J : I {{\n{member} }}{Main}", errors);

    // ---- What implements a member ----

    [Theory]
    [InlineData("func F()", "override func F() { }")]
    [InlineData("func F()", "public override func F() { }")]
    [InlineData("func F()", "final override func F() { }")]
    [InlineData("func F()", "abstract override func F()")]
    [InlineData("func F(a: Int, b: String): Int", "override func F(x: Int, y: String): Int = x")]
    [InlineData("func F(): Any", "override func F(): String = \"\"")]
    [InlineData("func F(): Any", "override func F() = \"\"")]
    [InlineData("func F(): I", "override func F(): C = self")]
    [InlineData("let P: Int", "override let P: Int = 1")]
    [InlineData("let P: Int", "override let P = 1")]
    [InlineData("let P: Int", "override var P: Int = 1")]
    [InlineData("let P: Int", "override var P: Int get() = 1")]
    [InlineData("let P: Int", "abstract override var P: Int")]
    [InlineData("let P: Int", "override var P: Int = 1\nprotected set")]
    [InlineData("let P: Any", "override let P: String = \"\"")]
    [InlineData("var P: Int", "override var P: Int = 1")]
    [InlineData("var P: Int\nget\nset", "override var P: Int get() = 1 set(v) { }")]
    public void MemberThatFits_Implements(string ofInterface, string inClass)
        => AssertNoDiagnostics($"interface I {{\n{ofInterface} }}; abstract class C : I {{\n{inClass} }}{Main}");

    [Theory]
    [InlineData("func F()", "func F() { }", "SILK2122 4:6: 'F' must be marked 'override' because it overrides 'I.F'\n2:6: 'I.F' is declared here")]
    [InlineData("let P: Int", "let P: Int = 1", "SILK2122 4:5: 'P' must be marked 'override' because it overrides 'I.P'\n2:5: 'I.P' is declared here")]
    [InlineData("func F(): Int = 1", "func F(): String = \"\"", "SILK2122 4:6: 'F' would hide 'I.F'; give it another name\n2:6: 'I.F' is declared here")]
    [InlineData("func F()", "override func G() { }", "SILK2198 3:7: 'C' does not implement 'I.F()'", "SILK2124 4:15: 'G' overrides nothing; no base type of 'C' has a member named 'G'")]
    [InlineData("func F()", "override func F(n: Int) { }", "SILK2125 4:15: 'F(Int)' overrides nothing; 'I' declares 'F()'\n2:6: 'I.F' is declared here")]
    [InlineData("func F()", "private override func F() { }", "SILK2163 4:1: 'F' must be 'public' like 'I.F'\n2:6: 'I.F' is declared here")]
    [InlineData("func F()", "protected override func F() { }", "SILK2163 4:1: 'F' must be 'public' like 'I.F'\n2:6: 'I.F' is declared here")]
    [InlineData("func F()", "internal override func F() { }", "SILK2163 4:1: 'F' must be 'public' like 'I.F'\n2:6: 'I.F' is declared here")]
    [InlineData("let P: Int", "internal override let P: Int = 1", "SILK2163 4:1: 'P' must be 'public' like 'I.P'\n2:5: 'I.P' is declared here")]
    [InlineData("var P: Int", "override var P: Int = 1\nprivate set", "SILK2213 5:1: The setter of 'P' must be 'public' like that of 'I.P'; remove 'private'\n2:5: 'I.P' is declared here")]
    [InlineData("var P: Int", "override var P: Int = 1\ninternal set", "SILK2213 5:1: The setter of 'P' must be 'public' like that of 'I.P'; remove 'internal'\n2:5: 'I.P' is declared here")]
    [InlineData("var P: Int", "override let P: Int = 1", "SILK2211 4:14: Property 'P' must be declared with 'var' because 'I.P' has a setter\n2:5: 'I.P' is declared here")]
    [InlineData("var P: Int", "override var P: Int get() = 1", "SILK2211 4:14: Property 'P' must have a setter because 'I.P' has one\n2:5: 'I.P' is declared here")]
    [InlineData("var P: Any", "override let P: Int = 1", "SILK2211 4:14: Property 'P' must be declared with 'var' because 'I.P' has a setter\n2:5: 'I.P' is declared here", "SILK2126 4:17: 'P' returns 'Int', but 'I.P' returns 'Any'; a property with a setter has the same type\n2:5: 'I.P' is declared here")]
    [InlineData("func F(): Int", "override func F(): String = \"\"", $"SILK2126 4:20: 'F' returns 'String', but 'I.F' returns 'Int'; {Returns}\n2:6: 'I.F' is declared here")]
    [InlineData("func F(): Int", "override func F() = \"\"", $"SILK2126 4:15: 'F' returns 'String', but 'I.F' returns 'Int'; {Returns}\n2:6: 'I.F' is declared here")]
    [InlineData("func F(): Any", "override func F(): Int = 1", $"SILK2126 4:20: 'F' returns 'Int', but 'I.F' returns 'Any'; {Returns}\n2:6: 'I.F' is declared here")]
    [InlineData("let P: Int", "override let P = \"\"", $"SILK2126 4:14: 'P' returns 'String', but 'I.P' returns 'Int'; {Returns}\n2:5: 'I.P' is declared here")]
    [InlineData("var P: Any", "override var P: String = \"\"", "SILK2126 4:17: 'P' returns 'String', but 'I.P' returns 'Any'; a property with a setter has the same type\n2:5: 'I.P' is declared here")]
    [InlineData("func F(n: Int)", "override func F(n: Int = 1) { }", "SILK2199 4:26: Parameter 'n' cannot have a default value in an override; the overridden member declares the defaults\n2:6: 'I.F' is declared here")]
    [InlineData("func F()", "let F: Int = 1", "SILK2129 4:5: 'F' would hide the inherited method 'I.F'\n2:6: 'I.F' is declared here\n4:5: To have both, implement 'I.F' explicitly, as 'override func I.F()'")]
    [InlineData("func F()", "override let F: Int = 1", "SILK2129 4:14: 'F' would hide the inherited method 'I.F'\n2:6: 'I.F' is declared here")]
    [InlineData("let P: Int", "func P(): Int = 1", "SILK2129 4:6: 'P' would hide the inherited property 'I.P'\n2:5: 'I.P' is declared here\n4:6: To have both, implement 'I.P' explicitly, as 'override let I.P: Int'")]
    [InlineData("func F()", "class F", "SILK2129 4:7: 'F' would hide the inherited method 'I.F'\n2:6: 'I.F' is declared here\n4:7: To have both, implement 'I.F' explicitly, as 'override func I.F()'")]
    [InlineData("func F(m: Unknown)", "override func F(m: Int) { }", "SILK2014 2:11: The type 'Unknown' could not be found")]
    public void MemberThatDoesNotFit_IsReportedOnce(string ofInterface, string inClass, params string[] errors)
        => AssertErrors($"interface I {{\n{ofInterface} }}\nclass C : I {{\n{inClass} }}{Main}", errors);

    /// <summary>
    /// The setter that a class adds to a <c>let</c> of an interface can be less visible than the property, but not
    /// <c>private</c> where a subclass can override the property.
    /// </summary>
    [Theory]
    [InlineData("class", "override")]
    [InlineData("open class", "final override")]
    [InlineData("open class", "override", "SILK2212 3:1: 'override' property 'P' cannot have a 'private' setter")]
    public void PrivateSetterThatAnImplementationAdds_NeedsAPropertyThatNoSubclassOverrides(string keyword, string modifiers, params string[] errors)
        => AssertErrors($"interface I {{ let P: Int }}\n{keyword} C : I {{ {modifiers} var P: Int = 1\nprivate set }}{Main}", errors);

    [Theory]
    [InlineData("class C(override let P: Int, override var Q: Any) : I")]
    [InlineData("class C(final override var P: Int, override var Q: Any) : I")]
    [InlineData("class C(let P: Int, override var Q: Any) : I", "SILK2122 1:13: 'P' must be marked 'override' because it overrides 'I.P'\n2:19: 'I.P' is declared here")]
    [InlineData("class C(override P: Int, override var Q: Any) : I", "SILK2109 1:9: 'override' does not apply to a constructor parameter without 'let' or 'var'")]
    [InlineData("class C(override let P: Int, override let Q: Any) : I", "SILK2211 1:43: Property 'Q' must be declared with 'var' because 'I.Q' has a setter\n2:31: 'I.Q' is declared here")]
    public void PropertyOfThePrimaryConstructor_CanImplement(string declaration, params string[] errors)
        => AssertErrors($"{declaration}\ninterface I {{ let P: Int; var Q: Any }}{Main}", errors);

    // ---- What is missing ----

    /// <summary>
    /// The missing members are listed in the order of the headers, each interface followed by those that it extends and that have
    /// not come yet.
    /// </summary>
    [Fact]
    public void ClassThatLeavesMembersOut_IsReportedOnce_WithAllOfThem()
        => AssertErrors(
            $$"""
            interface Top { func T(n: Int): Int }
            interface A : Top { var P: Int; func F() }
            interface B : Top { let Q: String }
            abstract class Base : B { abstract func Own() }
            class C : Base(), A
            class D : A { override func F() { } }{{Main}}
            """,
            "SILK2198 5:7: 'C' does not implement 'Base.Own()', 'A.P: Int', 'A.F()', 'Top.T(Int): Int' and 'B.Q: String'",
            "SILK2198 6:7: 'D' does not implement 'A.P: Int' and 'Top.T(Int): Int'");

    /// <summary>
    /// A member that the class inherits implements one of an interface, whether it is open or not.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int = 1", "func F(): Int")]
    [InlineData("open func F(): Int = 1", "func F(): Int")]
    [InlineData("func F() = 1", "func F(): Int")]
    [InlineData("func F() = Other()", "func F(): Int")]
    [InlineData("func F(): String = \"\"", "func F(): Any")]
    [InlineData("var F: Int = 1", "var F: Int")]
    [InlineData("var F: Int = 1", "let F: Int")]
    [InlineData("let F = 1", "let F: Int")]
    [InlineData("func F(n: Int = 1) { }", "func F(n: Int)")]
    [InlineData("func F() = Missing()", "func F(): Int", "SILK2002 3:30: The function 'Missing' does not exist")]
    [InlineData("func F(n: Unknown) { }", "func F(n: Int)", "SILK2014 3:29: The type 'Unknown' could not be found")]
    [InlineData("internal func F(): Int = 1", "func F(): Int", "SILK2340 1:19: 'Base.F' cannot implement 'I.F' because it is internal; implement it explicitly, as 'override func I.F'\n3:33: 'Base.F' is declared here")]
    [InlineData("protected func F(): Int = 1", "func F(): Int", "SILK2340 1:19: 'Base.F' cannot implement 'I.F' because it is protected; implement it explicitly, as 'override func I.F'\n3:34: 'Base.F' is declared here")]
    [InlineData("protected func F(): String = \"\"", "func F(): Int", "SILK2340 1:19: 'Base.F' cannot implement 'I.F' because it is protected; implement it explicitly, as 'override func I.F'\n3:34: 'Base.F' is declared here")]
    [InlineData("internal let F: Int = 1", "let F: Int", "SILK2340 1:19: 'Base.F' cannot implement 'I.F' because it is internal; implement it explicitly, as 'override let I.F'\n3:32: 'Base.F' is declared here")]
    [InlineData("protected var F: Int = 1", "var F: Int", "SILK2340 1:19: 'Base.F' cannot implement 'I.F' because it is protected; implement it explicitly, as 'override var I.F'\n3:33: 'Base.F' is declared here")]
    [InlineData("protected func F(n: Int): Int = 1", "func F(): Int", "SILK2198 1:7: 'C' does not implement 'I.F(): Int'")]
    [InlineData("private func F(): Int = 1", "func F(): Int", "SILK2198 1:7: 'C' does not implement 'I.F(): Int'")]
    [InlineData("func F(n: Int): Int = 1", "func F(): Int", "SILK2198 1:7: 'C' does not implement 'I.F(): Int'")]
    [InlineData("let F: Int = 1", "func F(): Int", "SILK2198 1:7: 'C' does not implement 'I.F(): Int'")]
    [InlineData("let F: Int = 1", "var F: Int", "SILK2198 1:7: 'C' does not implement 'I.F: Int'")]
    [InlineData("var F: Int = 1\nprivate set", "var F: Int", "SILK2198 1:7: 'C' does not implement 'I.F: Int'")]
    [InlineData("func F(): String = \"\"", "func F(): Int", "SILK2225 1:19: 'C' cannot inherit both 'Base.F' and 'I.F' because no return type fits both\n3:24: 'Base.F' is declared here\n2:20: 'I.F' is declared here")]
    public void InheritedMember_ImplementsOneOfAnInterface(string inBase, string ofInterface, params string[] errors)
        => AssertErrors($"class C : Base(), I\ninterface I {{ {(ofInterface.StartsWith("func", StringComparison.Ordinal) ? ofInterface : $"     {ofInterface}")} }}\nopen class Base {{ {inBase} }}\nfunc Other(): Int = 1{Main}", errors);

    [Fact]
    public void MemberOfADotNetBaseClass_ImplementsOneOfAnInterface()
        => AssertErrors(
            $$"""
            interface I { let Message: String; func GetBaseException(): Exception }
            interface J { let Message: Int }
            class Fine : Exception("a"), I
            class Wrong : Exception("a"), J{{Main}}
            """,
            "SILK2225 4:31: 'Wrong' cannot inherit both 'Exception.Message' and 'J.Message' because no return type fits both\n2:19: 'J.Message' is declared here");

    /// <summary>
    /// An abstract class may leave members to its subclasses, and call them. A subclass that is not abstract supplies them.
    /// </summary>
    [Fact]
    public void AbstractClass_CanLeaveMembersOut()
        => AssertErrors(
            $$"""
            interface I { func F(): Int; let P: Int }
            abstract class A : I { func Sum(): Int = F() + self.F() + P + self.P }
            abstract class B : A() { override func F(): Int = 1 }
            class C : B() { override let P: Int = 1 }
            class D : B(){{Main}}
            """,
            "SILK2198 5:7: 'D' does not implement 'I.P: Int'");

    // ---- Several interfaces with the same member ----

    [Theory]
    [InlineData("func F(): Int", "func F(): Int", "override func F(): Int = 1")]
    [InlineData("func F(): Any", "func F(): String", "override func F(): String = \"\"")]
    [InlineData("func F(): I", "func F(): J", "override func F(): C = self")]
    [InlineData("let F: Any", "let F: String", "override let F: String = \"\"")]
    [InlineData("let F: Int", "var F: Int", "override var F: Int = 1")]
    [InlineData("func F(): Any", "func F(): String", "override func F(): Any = \"\"", $"SILK2126 4:20: 'F' returns 'Any', but 'J.F' returns 'String'; {Returns}\n2:6: 'J.F' is declared here")]
    [InlineData("let F: Int", "var F: Int", "override let F: Int = 1", "SILK2211 4:14: Property 'F' must be declared with 'var' because 'J.F' has a setter\n2:5: 'J.F' is declared here")]
    [InlineData("func F()", "let F: Int", "func F() { }", "SILK2129 4:6: 'F' would hide the inherited property 'J.F'\n2:5: 'J.F' is declared here\n4:6: To have both, implement 'J.F' explicitly, as 'override let J.F: Int'")]
    public void OneMember_CanImplementThoseOfTwoInterfaces(string first, string second, string inClass, params string[] errors)
        => AssertErrors($"interface I {{ {first} }}; interface J {{\n{second} }}\nclass C : I, J {{\n{inClass} }}{Main}", errors);

    /// <summary>
    /// A class cannot list two interfaces whose members no one member can implement, also through an interface that extends
    /// both, which is allowed.
    /// </summary>
    [Theory]
    [InlineData("func F(): String", "func F(): Int", "SILK2225 3:14: 'C' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n1:19: 'I.F' is declared here\n2:19: 'J.F' is declared here\n3:14: To have both, implement them explicitly, as 'override func I.F()' and 'override func J.F()'")]
    [InlineData("func F(): Version", "func F(): Random", "SILK2225 3:14: 'C' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n1:19: 'I.F' is declared here\n2:19: 'J.F' is declared here\n3:14: To have both, implement them explicitly, as 'override func I.F()' and 'override func J.F()'")]
    [InlineData("func F(): Int", "func F()", "SILK2225 3:14: 'C' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n1:19: 'I.F' is declared here\n2:19: 'J.F' is declared here\n3:14: To have both, implement them explicitly, as 'override func I.F()' and 'override func J.F()'")]
    [InlineData("func F(): Int", "func F(): Any", "SILK2226 3:14: 'C' cannot implement 'J.F' because its type and the type of 'I.F' differ by boxing, which is not yet supported\n1:19: 'I.F' is declared here\n2:19: 'J.F' is declared here")]
    [InlineData("func F(): Any", "func F(): Int", "SILK2226 3:14: 'C' cannot implement 'I.F' because its type and the type of 'J.F' differ by boxing, which is not yet supported\n1:19: 'I.F' is declared here\n2:19: 'J.F' is declared here")]
    [InlineData("var  F: Any", "var  F: String", "SILK2225 3:14: 'C' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n1:19: 'I.F' is declared here\n2:19: 'J.F' is declared here\n3:14: To have both, implement them explicitly, as 'override var I.F: Any' and 'override var J.F: String'")]
    public void InterfacesWhoseMembersNoneCanImplement_CannotBeListedByOneClass(string first, string second, string error)
    {
        var interfaces = $"interface I{{ {first} }}\ninterface J{{ {second} }}";
        AssertErrors($"{interfaces}\nclass C : I, J { "{ }" }{Main}", error);
        AssertErrors($"{interfaces}\nabstract class C : I, J{Main}", error.Replace("3:14", "3:23", StringComparison.Ordinal));
        AssertNoDiagnostics($"{interfaces}\ninterface C : I, J{Main}");
        // Which of them a use means is then not known.
        AssertErrors($"{interfaces}\nabstract class C : I, J {{ func G() {{ F(); self.F() }} }}{Main}", error.Replace("3:14", "3:23", StringComparison.Ordinal));
        // It is not reported again at a class that inherits both from this one.
        AssertErrors($"{interfaces}\ninterface Both : I, J\nopen class C : Both\nclass D : C(), J{Main}", error.Replace("3:14", "4:16", StringComparison.Ordinal));
    }

    // ---- Values of an interface ----

    [Fact]
    public void Object_ConvertsToItsInterfaces_ButNotBack()
        => AssertErrors(
            """
            interface I; interface J : I; interface Other
            open class A : J { }
            class B : A()
            func Take(b: B) { }
            func Give(i: I): B = i
            class Holder { var P: B = B(); let Q: I = B() }
            func Defaults(i: I = B(), j: J = A()) { }
            func Main() {
                let j: J = B()
                var i: I = j
                i = A()
                Defaults(B(), j)
                let b: B = i
                Take(i)
                Holder().P = i
                let other: Other = i
                j = i
            }
            """,
            "SILK2009 5:22: Cannot convert type 'I' to 'B'",
            "SILK2009 13:16: Cannot convert type 'I' to 'B'",
            "SILK2007 14:10: Argument for parameter 'b' of 'Take': cannot convert type 'I' to 'B'",
            "SILK2009 15:18: Cannot convert type 'I' to 'B'",
            "SILK2009 16:24: Cannot convert type 'I' to 'Other'",
            "SILK2022 17:5: Cannot assign to 'j' because it is declared with 'let'; declare it with 'var' to allow changes");

    [Fact]
    public void ValueOfAnInterface_HasOnlyTheMembersOfTheInterface()
        => AssertErrors(
            """
            interface Top { func T(n: Int): Int }
            interface I : Top { let P: Int; func F(count: Int): Int }
            class C : I { override let P: Int = 1; override func F(n: Int): Int = n; override func T(n: Int): Int = n; func Own() { } }
            func Main() {
                let i: I = C()
                i.F(count: 1) + i.T(1) + i.P + i.GetHashCode()
                i.ToString() + i.GetType()
                i.Own()
                i.P = 2
                i.F(n: 1)
                i.T()
                i.F
            }
            """,
            "SILK2065 8:7: The type 'I' has no member named 'Own'",
            "SILK2022 9:7: Cannot assign to 'P' because it is declared with 'let'; declare it with 'var' to allow changes",
            "SILK2047 10:9: 'I.F' has no parameter named 'n'",
            "SILK2050 11:9: No argument for parameter 'n' of 'Top.T'",
            "SILK2084 12:7: 'I.F' is a method and must be called");

    /// <summary>
    /// A type with an interface that is not known may have any member, and may convert to any interface.
    /// </summary>
    [Theory]
    [InlineData("class C : Missing")]
    [InlineData("class C : I { }\ninterface I : Missing")]
    [InlineData("class C : B() { }\nopen class B : I\ninterface I : Missing")]
    public void TypeWithAnUnknownInterface_IsNotReportedAtItsUses(string declarations)
    {
        var source = $"{declarations}\ninterface Other\nfunc Main() {{ let o: Other = C(); C().Unknown(); C().Value = 1; C()[0] }}";
        var (_, diagnostics, _) = Analyze(source);
        Assert.Equal(["The type 'Missing' could not be found"], diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    /// <summary>
    /// An override in a class with an unknown interface may be of a member of that.
    /// </summary>
    [Fact]
    public void OverrideInAClassWithAnUnknownInterface_IsNotReported()
        => AssertErrors(
            $"class C(override let Q: Int) : Missing {{ override func F() {{ }}; override let P: Int = 1 }}{Main}",
            "SILK2014 1:32: The type 'Missing' could not be found");

    // ---- Members of base classes and interfaces together ----

    /// <summary>
    /// An override fits the member of the base class and those of the interfaces, or the first that it does not fit is
    /// reported.
    /// </summary>
    [Theory]
    [InlineData("open func F(): Any = 1", "func F(): String", "override func F(): String = \"\"")]
    [InlineData("open func F(): Any = 1", "func F(): String", "override func F(): Any = 2", $"SILK2126 4:20: 'F' returns 'Any', but 'I.F' returns 'String'; {Returns}\n1:20: 'I.F' is declared here")]
    [InlineData("open func F(): Any = 1", "func F(): String", "override func F() = Random()", $"SILK2126 4:15: 'F' returns 'Random', but 'I.F' returns 'String'; {Returns}\n1:20: 'I.F' is declared here")]
    [InlineData("open let F: Any = 1", "let  F: String", "override let F: Any = 2", $"SILK2126 4:17: 'F' returns 'Any', but 'I.F' returns 'String'; {Returns}\n1:20: 'I.F' is declared here")]
    [InlineData("open let F: Int = 1", "var  F: Int", "override let F: Int = 2", "SILK2211 4:14: Property 'F' must be declared with 'var' because 'I.F' has a setter\n1:20: 'I.F' is declared here")]
    [InlineData("open var F: Int = 1", "var  F: Int", "override let F: Int = 2", "SILK2211 4:14: Property 'F' must be declared with 'var' because 'A.F' has a setter\n2:25: 'A.F' is declared here")]
    [InlineData("open let F: Int = 1", "var  F: Int", "override var F: Int = 2\nprivate set", "SILK2213 5:1: The setter of 'F' must be 'public' like that of 'I.F'; remove 'private'\n1:20: 'I.F' is declared here")]
    [InlineData("open var F: Any = 1\nprotected set", "let  F: String", "override var F: Any = 2", "SILK2126 5:17: 'F' returns 'Any', but 'I.F' returns 'String'; a property with a setter has the same type\n1:20: 'I.F' is declared here")]
    [InlineData("protected open func F() { }", "func F()", "override func F() { }", "SILK2340 4:15: 'C.F' cannot implement 'I.F' because it is protected; implement it explicitly, as 'override func I.F'")]
    [InlineData("protected open let F: Int = 1", "let  F: Int", "override let F: Int = 1", "SILK2340 4:14: 'C.F' cannot implement 'I.F' because it is protected; implement it explicitly, as 'override let I.F'")]
    public void OverrideOfABaseMember_AlsoFitsTheInterface(string inBase, string ofInterface, string inClass, params string[] errors)
        => AssertErrors($"interface I {{ {ofInterface} }}\nopen class A {{ {inBase} }}\nclass C : A(), I {{\n{inClass} }}{Main}", errors);

    /// <summary>
    /// A base class and an interface whose members no type fits are the only error, whatever the class declares.
    /// </summary>
    [Theory]
    [InlineData("override func F(): Int = 1")]
    [InlineData("override func F(): String = \"\"")]
    [InlineData("override func F() = 1")]
    [InlineData("")]
    public void ConflictWithABaseMember_IsReportedOnce(string member)
        => AssertErrors(
            $"interface I {{ func F(): String }}\ninterface J {{ func F(): Int }}\nopen class A : I {{ override func F(): String = \"\" }}\nclass B : A(), J {{ {member} }}{Main}",
            "SILK2225 4:16: 'B' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here\n4:16: To have both, implement 'J.F' explicitly, as 'override func J.F()'");

    [Theory]
    [InlineData("override let F: Int = 1")]
    [InlineData("override let F = 1")]
    public void ConflictWithABaseProperty_IsReportedOnce(string member)
        => AssertErrors(
            $"interface I {{ let F: String }}\ninterface J {{ let F: Int }}\nopen class A : I {{ override let F: String = \"\" }}\nclass B : A(), J {{ {member} }}{Main}",
            "SILK2225 4:16: 'B' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n1:19: 'I.F' is declared here\n2:19: 'J.F' is declared here\n4:16: To have both, implement 'J.F' explicitly, as 'override let J.F: Int'");

    /// <summary>
    /// Only two interface members can differ by boxing. No method returning <c>Int</c> overrides one of a class returning
    /// <c>Any</c>, whether it is open or not.
    /// </summary>
    [Theory]
    [InlineData("open func Read(): Any = 1", "Int")]
    [InlineData("     func Read(): Any = 1", "Int")]
    [InlineData("     func Read(): Int = 1", "Any")]
    public void InheritedMemberThatDiffersByBoxing_DoesNotFit(string inBase, string type)
        => AssertErrors(
            $"class C : Base(), Reader\ninterface Reader {{ func Read(): {type} }}\nopen class Base {{\n{inBase} }}{Main}",
            $"SILK2225 1:19: 'C' cannot inherit both 'Base.Read' and 'Reader.Read' because no return type fits both\n4:11: 'Base.Read' is declared here\n2:25: 'Reader.Read' is declared here");

    /// <summary>
    /// A .NET member implements one of an interface only if it is a public member of the object, never returns null, and has
    /// the setter that the interface needs.
    /// </summary>
    [Theory]
    [InlineData("System.IO.StringReader(\"\")", "func ReadLine(): String", "ReadLine(): String", "StringReader.ReadLine' returns 'String?'")]
    [InlineData("Exception(\"\")", "let HelpLink: String", "HelpLink: String", "Exception.HelpLink' is of type 'String?'")]
    [InlineData("Exception(\"\")", "var Message: String", "Message: String")]
    [InlineData("Exception(\"\")", "var Message: String?", "Message: String?")]
    [InlineData("Exception(\"\")", "var StackTrace: String", "StackTrace: String")]
    [InlineData("Random(1)", "let Shared: Random", "Shared: Random")]
    [InlineData("System.IO.StringReader(\"\")", "func ReadLineAsync(): Int", "ReadLineAsync(): Int")]
    [InlineData("System.IO.StringReader(\"\")", "func Synchronized(reader: System.IO.TextReader): System.IO.TextReader", "Synchronized(TextReader): TextReader")]
    public void DotNetMemberThatDoesNotFit_ImplementsNothing(string baseClass, string member, string missing, string? note = null)
        => AssertErrors(
            $"interface I {{ {member} }}\nclass C : {baseClass}, I{Main}",
            $"SILK2198 2:7: 'C' does not implement 'I.{missing}'{(note is null ? "" : $"\n2:11: '{note}")}");

    /// <summary>
    /// A note says what the member of the base class takes or returns if it would implement that of the interface but for a <c>?</c>.
    /// </summary>
    [Theory]
    [InlineData("func F(s: String): String", "func F(s: String): String? = null", "F(String): String", "returns 'String?'")]
    [InlineData("func F(s: String?)", "func F(t: String) { }", "F(String?)", "takes 'String' for 't'")]
    [InlineData("func F(n: Int?): Int", "func F(n: Int): Int = n", "F(Int?): Int", "takes 'Int' for 'n'")]
    [InlineData("func F(a: Int, b: Int?, c: String?): String", "func F(a: Int?, b: Int?, c: String): String? = c", "F(Int, Int?, String?): String", "takes 'Int?' for 'a' and 'String' for 'c' and returns 'String?'")]
    [InlineData("func F(s: String?): String?", "func F(s: String): String = s", "F(String?): String?", "takes 'String' for 's'")]
    [InlineData("let F: String", "let F: String? = null", "F: String", "is of type 'String?'")]
    [InlineData("func F(s: String): String", "func F(n: Int): String? = null", "F(String): String", null)]
    [InlineData("func F(s: String): String", "private func F(s: String): String? = null", "F(String): String", null)]
    public void InheritedMemberThatDiffersOnlyInNull_IsNoted(string member, string inherited, string missing, string? note)
    {
        var expected = $"SILK2198 3:7: 'C' does not implement 'I.{missing}'{(note is null ? "" : $"\n3:11: 'B.F' {note}")}";
        AssertErrors($"interface I {{ {member} }}\nopen class B {{ {inherited} }}\nclass C : B(), I{Main}", expected);
        AssertErrors($"interface I {{ {member} }}\nopen class A {{ {inherited} }}; open class B : A()\nclass C : B(), I{Main}", expected.Replace("'B.F'", "'A.F'", StringComparison.Ordinal));
    }

    /// <summary>
    /// A member that is not public wins over a default too, but cannot implement the interface member, so the
    /// error names it and says what to do. One explicit implementation is enough for members that override the same one.
    /// </summary>
    [Theory]
    [InlineData("class C : B(), A", "SILK2340 5:16: 'B.F' cannot implement 'A.F' because it is protected; implement it explicitly, as 'override func A.F'\n4:36: 'B.F' is declared here")]
    [InlineData("class C : B(), L, R", "SILK2340 5:16: 'B.F' cannot implement 'L.F' because it is protected; implement it explicitly, as 'override func L.F'\n4:36: 'B.F' is declared here")]
    [InlineData("abstract class D : B(), A; class C : D()", "SILK2340 5:34: 'B.F' cannot implement 'A.F' because it is protected; list 'A' and implement it explicitly, as 'override func A.F'\n4:36: 'B.F' is declared here")]
    [InlineData("class C : B(), A { override func F() = 3 }", "SILK2340 5:34: 'C.F' cannot implement 'A.F' because it is protected; implement it explicitly, as 'override func A.F'")]
    [InlineData("open class D : B(), A; class C : D()", "SILK2340 5:21: 'B.F' cannot implement 'A.F' because it is protected; implement it explicitly, as 'override func A.F'\n4:36: 'B.F' is declared here")]
    [InlineData("class C : B(), A { override func A.F() = 3 }")]
    [InlineData("class C : B(), L, R { override func L.F() = 3 }")]
    [InlineData("abstract class D : B(), A; class C : D(), A { override func A.F() = 3 }")]
    [InlineData("class C : B(), A { override func F() = 3; override func A.F() = 4 }")]
    [InlineData("class C : B(), A { override func F(): String = \"\" }", "SILK2126 5:39: 'F' returns 'String', but 'B.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it\n4:36: 'B.F' is declared here")]
    public void MemberThatIsNotPublic_CannotImplementOneWithADefault(string declaration, params string[] errors)
        => AssertErrors(
            $$"""
            interface A { func F(): Int = 1 }
            interface L : A { override func F(): Int }
            interface R : A { override func F(): Int }
            open class B { protected open func F(): Int = 2 }
            {{declaration}}{{Main}}
            """,
            errors);

    /// <summary>
    /// Interfaces that have nothing to do with each other need an explicit implementation each.
    /// </summary>
    [Fact]
    public void MemberThatIsNotPublic_IsReportedForEachInterface()
        => AssertErrors(
            $"interface I {{ let P: Int }}\ninterface J {{ var P: Int }}\nopen class B {{ protected let P: Int = 1 }}\nclass C : B(), I, J{Main}",
            "SILK2340 4:16: 'B.P' cannot implement 'I.P' because it is protected; implement it explicitly, as 'override let I.P'\n3:30: 'B.P' is declared here",
            "SILK2340 4:19: 'B.P' cannot implement 'J.P' because it is protected; implement it explicitly, as 'override var J.P'\n3:30: 'B.P' is declared here");

    /// <summary>
    /// Only a class that can use a <c>private</c> member of its base class, because it is nested in that, has it. For others
    /// the default runs, or the member is missing.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int = 1", "}\nclass C : B(), I")]
    [InlineData("func F(): Int", "}\nclass C : B(), I", "SILK2198 3:7: 'C' does not implement 'I.F(): Int'")]
    [InlineData("func F(): Int = 1", "\nclass C : B(), I }", "SILK2340 3:16: 'B.F' cannot implement 'I.F' because it is private; implement it explicitly, as 'override func I.F'\n2:29: 'B.F' is declared here")]
    public void PrivateMember_CountsOnlyWhereItCanBeUsed(string ofInterface, string subclass, params string[] errors)
        => AssertErrors($"interface I {{ {ofInterface} }}\nopen class B {{ private func F(): Int = 2 {subclass}{Main}", errors);

    /// <summary>
    /// The generated <c>Copy</c> of a struct is as visible as its constructor properties, and declared nowhere.
    /// </summary>
    [Theory]
    [InlineData("func Copy(x: Int): S", "private let x: Int", "", "SILK2340 2:32: 'S.Copy' cannot implement 'I.Copy' because it is private; implement it explicitly, as 'override func I.Copy'")]
    [InlineData("func Copy(x: Int): S = S(1)", "internal let x: Int", "", "SILK2340 2:33: 'S.Copy' cannot implement 'I.Copy' because it is internal; implement it explicitly, as 'override func I.Copy'")]
    [InlineData("func Copy(x: Int): S", "private let x: Int", " { func Copy(y: String): Int = 1 }", "SILK2340 2:32: 'S.Copy(Int)' cannot implement 'I.Copy(Int)' because it is private; implement it explicitly, as 'override func I.Copy'")]
    [InlineData("func Copy(x: Int): S", "private let x: Int", " { override func I.Copy(x: Int): S = S(x) }")]
    public void GeneratedCopyThatIsNotPublic_CannotImplementOneOfAnInterface(string member, string parameter, string body, params string[] errors)
        => AssertErrors($"interface I {{ {member} }}\nstruct S({parameter}) : I{body}{Main}", errors);

    /// <summary>
    /// The parameter types tell which one of several methods of the name is meant.
    /// </summary>
    [Fact]
    public void OverloadThatIsNotPublic_IsNamedWithItsParameters()
        => AssertErrors(
            $"interface I {{ func F(): Int = 1; func F(x: Int): Int = 2 }}\nopen class B {{\nprotected func F(): Int = 1\nprotected func F(x: Int): Int = 1 }}\nclass C : B(), I{Main}",
            "SILK2340 5:16: 'B.F()' cannot implement 'I.F()' because it is protected; implement it explicitly, as 'override func I.F'\n3:16: 'B.F' is declared here",
            "SILK2340 5:16: 'B.F(Int)' cannot implement 'I.F(Int)' because it is protected; implement it explicitly, as 'override func I.F'\n4:16: 'B.F' is declared here");

    /// <summary>
    /// Both halves of the message name the interface as the class can write it.
    /// </summary>
    [Fact]
    public void MemberThatIsNotPublic_IsReportedWithTheNameOfANestedInterface()
        => AssertErrors(
            $"interface I {{ func F(): Int = 1 }}\nopen class O {{ interface I {{ func F(): Int = 2 }} }}\nopen class B {{ protected func F(): Int = 2 }}\nclass C : B(), O.I, I{Main}",
            "SILK2340 4:16: 'B.F' cannot implement 'O.I.F' because it is protected; implement it explicitly, as 'override func O.I.F'\n3:31: 'B.F' is declared here",
            "SILK2340 4:21: 'B.F' cannot implement 'I.F' because it is protected; implement it explicitly, as 'override func I.F'\n3:31: 'B.F' is declared here");

    /// <summary>
    /// The advice is only given to a class that can use the interface which its base class lists.
    /// </summary>
    [Theory]
    [InlineData("private", "class C : O.D()", "SILK2198 5:7: 'C' does not implement 'A.F(): Int'")]
    [InlineData("protected", "class C : O.D()", "SILK2198 5:7: 'C' does not implement 'A.F(): Int'")]
    [InlineData("protected", "class P : O() { class C : O.D() }", "SILK2340 5:23: 'B.F' cannot implement 'A.F' because it is protected; list 'A' and implement it explicitly, as 'override func A.F'\n3:31: 'B.F' is declared here")]
    [InlineData("protected", "class P : O() { class C : O.D(), A { override func A.F() = 3 } }")]
    public void InterfaceThatTheClassCannotUse_IsNotAdvised(string visibility, string declaration, params string[] errors)
        => AssertErrors(
            $$"""
            open class O {
            {{visibility}} interface A { func F(): Int = 1 }
            open class B { protected func F(): Int = 2 }
            public abstract class D : B(), A }
            {{declaration}}{{Main}}
            """,
            errors);

    /// <summary>
    /// The interface can have a longer name in the header than in the body of a class that inherits it as a nested type.
    /// </summary>
    [Theory]
    [InlineData("class C : D()", "SILK2340 4:7: 'B.F' cannot implement 'A.F' because it is protected; list 'O.A' and implement it explicitly, as 'override func A.F'\n2:42: 'B.F' is declared here")]
    [InlineData("class C : D(), O.A { override func A.F() = 3 }")]
    public void AdviceToListAnInterface_NamesItAsTheHeaderCan(string declaration, params string[] errors)
        => AssertErrors(
            $"open class O {{ interface A {{ func F(): Int = 1 }} }}\nopen class B : O() {{ protected open func F(): Int = 2 }}\nabstract class D : B(), O.A\n{declaration}{Main}",
            errors);

    /// <summary>
    /// Of the interfaces that override one member, the message names the one whose type an implementation of all must have.
    /// </summary>
    [Theory]
    [InlineData("class C : B(), R, L", "SILK2340 5:19: 'B.F' cannot implement 'L.F' because it is protected; implement it explicitly, as 'override func L.F'\n4:31: 'B.F' is declared here")]
    [InlineData("class C : B(), R, L { override func L.F() = \"\" }")]
    public void MemberThatIsNotPublic_IsReportedForTheMostSpecificOverride(string declaration, params string[] errors)
        => AssertErrors(
            $"interface A {{ func F(): Any }}\ninterface L : A {{ override func F(): String }}\ninterface R : A {{ override func F(): Any }}\nopen class B {{ protected func F(): Int = 2 }}\n{declaration}{Main}",
            errors);

    /// <summary>
    /// Where an explicit implementation of the base class does not fit, that is the reason, and not the member beside it.
    /// </summary>
    [Fact]
    public void MemberThatIsNotPublic_IsNotTheReasonBesideAnExplicitImplementation()
        => AssertErrors(
            $"interface I {{ let P: Int }}\ninterface J : I {{ override var P: Int }}\nopen class B {{ protected var P: Int = 2 }}\nopen class C : B(), I {{ override let I.P: Int = 3 }}\nclass D : C(), J{Main}",
            "SILK2198 5:7: 'D' does not implement 'J.P: Int'");

    /// <summary>
    /// An override with the wrong visibility is not called <c>protected</c> as well.
    /// </summary>
    [Theory]
    [InlineData(
        "class C : B(), I { override public func F() { } }",
        "SILK2163 3:29: 'F' must be 'protected' like 'B.F'\n2:36: 'B.F' is declared here")]
    [InlineData(
        "class C : B(), J { override public let P: Int = 2 }",
        "SILK2163 3:29: 'P' must be 'protected' like 'B.P'\n2:64: 'B.P' is declared here")]
    [InlineData(
        "class C(override public let P: Int) : B(), J",
        "SILK2163 3:18: 'P' must be 'protected' like 'B.P'\n2:64: 'B.P' is declared here")]
    public void OverrideWithAnotherVisibility_IsReportedAlone(string declaration, string error)
        => AssertErrors(
            $"interface I {{ func F() {{ }} }}; interface J {{ let P: Int }}\nopen class B {{ protected open func F() {{ }}; protected open let P: Int = 1 }}\n{declaration}{Main}",
            error);

    /// <summary>
    /// The error for a <c>protected</c> .NET member gives the same reason.
    /// </summary>
    [Theory]
    [InlineData(
        "class C : System.IO.StringReader(\"\"), I",
        "func Dispose(disposing: Bool)",
        "SILK2340 2:39: 'StringReader.Dispose(Bool)' cannot implement 'I.Dispose(Bool)' because it is protected; implement it explicitly, as 'override func I.Dispose'")]
    [InlineData(
        "class C : System.IO.StringReader(\"\"), I",
        "func Dispose(disposing: Bool) { }",
        "SILK2340 2:39: 'StringReader.Dispose(Bool)' cannot implement 'I.Dispose(Bool)' because it is protected; implement it explicitly, as 'override func I.Dispose'")]
    [InlineData(
        "class C : System.Collections.CollectionBase(), I",
        "let InnerList: System.Collections.ArrayList",
        "SILK2340 2:48: 'CollectionBase.InnerList' cannot implement 'I.InnerList' because it is protected; implement it explicitly, as 'override let I.InnerList'")]
    public void ProtectedDotNetMember_CannotImplementOneOfAnInterface(string declaration, string member, string error)
        => AssertErrors($"interface I {{ {member} }}\n{declaration}{Main}", error);

    [Fact]
    public void MethodThatImplementsAnotherMember_IsNotSaidToDifferInNull()
        => AssertErrors($"interface I {{ func F(n: Int?); func F(n: Int) }}\nclass C : I {{ override func F(n: Int) {{ }} }}{Main}", "SILK2198 2:7: 'C' does not implement 'I.F(Int?)'");

    /// <summary>
    /// A class that is not abstract is reported for what it leaves out, and its subclasses are not.
    /// </summary>
    [Fact]
    public void MemberThatABaseClassLeavesOut_IsNotReportedAtItsSubclasses()
        => AssertErrors(
            $"interface I {{ func F() }}\ninterface J : I {{ func G() }}\nopen class A : I\nclass B : A()\nclass C : A(), I\nclass D : A(), J{Main}",
            "SILK2198 3:12: 'A' does not implement 'I.F()'",
            "SILK2198 6:7: 'D' does not implement 'J.G()'");

    /// <summary>
    /// A property of two interfaces has a setter if one of them has, whichever comes first.
    /// </summary>
    [Theory]
    [InlineData("T, U")]
    [InlineData("U, T")]
    public void PropertyOfTwoInterfaces_CanBeAssigned_IfOneHasASetter(string interfaces)
        => AssertNoDiagnostics($"interface T {{ let P: Int }}\ninterface U {{ var P: Int }}\ninterface V : {interfaces}\nfunc F(v: V) {{ v.P = 1 }}{Main}");

    /// <summary>
    /// The members that a type inherits from its interfaces come before those of <c>Any</c>, also after a .NET base class.
    /// </summary>
    [Theory]
    [InlineData("abstract class C : I")]
    [InlineData("abstract class C : Exception(\"\"), I")]
    [InlineData("interface C : I")]
    public void MethodOfAnInterface_ComesBeforeThoseOfAny(string declaration)
        => AssertErrors(
            $"interface I {{ func Equals(x: Int): String }}\n{declaration}\nfunc F(c: C): Int = c.Equals(1){Main}",
            "SILK2009 3:21: Cannot convert type 'String' to 'Int'");

    /// <summary>
    /// Of two types, the one with the broken header may be the more specific one, whichever interface comes first.
    /// </summary>
    [Theory]
    [InlineData("class Animal\nclass Dog : Animal()", "SILK2186 2:13: Class 'Animal' is final and cannot be extended; declare it 'open' to allow subclasses")]
    [InlineData("class Animal\nclass Dog : Missing()", "SILK2014 2:13: The type 'Missing' could not be found")]
    [InlineData("interface Animal\nclass Dog : Missing", "SILK2014 2:13: The type 'Missing' could not be found")]
    [InlineData("interface Animal\ninterface Dog : Missing", "SILK2014 2:17: The type 'Missing' could not be found")]
    public void MemberOfTwoInterfaces_WithATypeWithABrokenHeader_IsNotReported(string types, string error)
    {
        var bark = types.Contains("interface Dog", StringComparison.Ordinal) ? "func Bark()" : "func Bark() { }";
        foreach (var interfaces in (string[])["Source, Shop", "Shop, Source"])
        {
            AssertErrors(
                $$"""
                {{types}} { {{bark}} }
                interface Source { func Get(): Animal; let P: Animal }
                interface Shop { func Get(): Dog; let P: Dog }
                interface Both : {{interfaces}}
                abstract class Box : {{interfaces}} { func F() { Get().Bark(); P.Bark() } }
                func Take(dog: Dog) { }
                func T(both: Both, box: Box) { both.Get().Bark(); both.P.Bark(); box.Get().Bark(); box.P.Bark(); Take(both.Get()); let a: Animal = both.P }
                func Main() { }
                """,
                error);
        }
    }

    /// <summary>What neither of the two types can have is reported as well.</summary>
    [Fact]
    public void MemberOfTwoInterfaces_WithATypeWithABrokenHeader_IsReportedForAnotherType()
        => AssertErrors(
            """
            class Animal
            class Dog : Animal()
            interface Source { func Get(): Animal }
            interface Shop { func Get(): Dog }
            interface Both : Source, Shop
            func T(both: Both): Int = both.Get()
            func Main() { }
            """,
            "SILK2186 2:13: Class 'Animal' is final and cannot be extended; declare it 'open' to allow subclasses",
            "SILK2009 6:27: Cannot convert type 'Dog' to 'Int'");

    /// <summary>
    /// The error is at the header, so the uses that need the type listed there report nothing more.
    /// </summary>
    [Theory]
    [InlineData("interface C : B", "SILK2221 1:15: 'C' can list only interfaces, and 'B' is not an interface")]
    [InlineData("struct C : B", "SILK2221 1:12: 'C' can list only interfaces, and 'B' is not an interface")]
    [InlineData("struct C : B()", "SILK2111 1:13: A struct can list only interfaces after ':'")]
    [InlineData("struct C : B by Missing", "SILK2015 1:14: Delegation with 'by' is not yet supported by the compiler")]
    [InlineData("class C : B", "SILK2187 1:11: Cannot extend 'B' because it is a struct")]
    public void TypeThatCannotBeListed_IsNotReportedAtConversions(string declaration, string error)
        => AssertErrors(
            $"{declaration}\n{(declaration.StartsWith("class", StringComparison.Ordinal) ? "struct B" : "open class B")}\nfunc Take(b: B) {{ }}\nfunc F(c: C) {{ let b: B = c; Take(c); b is C; c as B; c == b }}\nfunc G(c: C): Int = c{Main}",
            error,
            "SILK2009 5:21: Cannot convert type 'C' to 'Int'");

    /// <summary>
    /// What an interface declares and is not supported yet is not reported again in a type that inherits it, and the code in
    /// a nested type cannot use the members of the class around it.
    /// </summary>
    [Fact]
    public void MembersThatAClassInheritsFromAnInterface_AreFoundInEveryLookup()
        => AssertErrors(
            $$"""
            interface I { subscript(i: Int): Int { get }
            operator func Plus(o: Int): Int
            func F(): Int; let P: Int }
            abstract class C : I { class Inner { func G(): Int = F() + P } }
            func Use(c: C) { c[0]; c + 1 }{{Main}}
            """,
            "SILK2015 1:15: A subscript is not yet supported by the compiler",
            "SILK2015 2:1: An 'operator' method is not yet supported by the compiler",
            "SILK2067 4:54: 'C.F' is not static; use it through a value of type 'C'",
            "SILK2067 4:60: 'C.P' is not static; use it through a value of type 'C'");

    /// <summary>
    /// A member of a class that is reported is not compared with an override below it, and neither is the interface member that
    /// the reported one was meant to implement.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int", "func F(): String = \"\"", "SILK2122 2:6: 'F' must be marked 'override' because it overrides 'I.F'")]
    [InlineData("func F(): Int", "func F() = \"\"", "SILK2122 2:6: 'F' must be marked 'override' because it overrides 'I.F'")]
    [InlineData("func F(): Int", "abstract func F(): String", "SILK2122 2:15: 'F' must be marked 'override' because it overrides 'I.F'")]
    [InlineData("func F(): Int", "private func F(): Int = 2", "SILK2122 2:14: 'F' must be marked 'override' instead of 'private' because it overrides 'I.F'")]
    [InlineData("func F(): Int", "override func F(): String = \"\"", $"SILK2126 2:20: 'F' returns 'String', but 'I.F' returns 'Int'; {Returns}")]
    [InlineData("func F(): Int", "override func F() = \"\"", $"SILK2126 2:15: 'F' returns 'String', but 'I.F' returns 'Int'; {Returns}")]
    [InlineData("func F(): Int", "private override func F(): Int = 2", "SILK2163 2:1: 'F' must be 'public' like 'I.F'")]
    [InlineData("let F: Int", "let F: String = \"\"", "SILK2122 2:5: 'F' must be marked 'override' because it overrides 'I.F'")]
    [InlineData("let F: Int", "let F = \"\"", "SILK2122 2:5: 'F' must be marked 'override' because it overrides 'I.F'")]
    [InlineData("let F: Int", "abstract let F: String", "SILK2122 2:14: 'F' must be marked 'override' because it overrides 'I.F'")]
    [InlineData("let F: Int", "private let F: Int = 2", "SILK2122 2:13: 'F' must be marked 'override' instead of 'private' because it overrides 'I.F'")]
    [InlineData("let F: Int", "override let F: String = \"\"", $"SILK2126 2:17: 'F' returns 'String', but 'I.F' returns 'Int'; {Returns}")]
    [InlineData("let F: Int", "override let F = \"\"", $"SILK2126 2:14: 'F' returns 'String', but 'I.F' returns 'Int'; {Returns}")]
    [InlineData("let F: Int", "private override let F: Int = 2", "SILK2163 2:1: 'F' must be 'public' like 'I.F'")]
    [InlineData("var F: Int", "override let F: Int = 2", "SILK2211 2:14: Property 'F' must be declared with 'var' because 'I.F' has a setter")]
    [InlineData("var F: Int", "var F: Int = 2\ninternal set", "SILK2122 2:5: 'F' must be marked 'override' because it overrides 'I.F'")]
    [InlineData("var F: Int", "override var F: Int = 2\ninternal set", "SILK2213 3:1: The setter of 'F' must be 'public' like that of 'I.F'; remove 'internal'")]
    public void OverrideBelowAWrongImplementation_IsNotReported(string ofInterface, string inBase, string error)
    {
        var isMethod = ofInterface.StartsWith("func", StringComparison.Ordinal);
        var keyword = isMethod ? "func" : ofInterface[..3];
        var parentheses = isMethod ? "()" : "";

        // The classes are nested, so that they also see a member that is 'private' by mistake.
        AssertErrors(
            $$"""
            interface I { {{ofInterface}} }; abstract class A : I {
            {{inBase}}
            open class B : A() { override {{keyword}} F{{parentheses}} = 3 }
            class C : B() { override {{keyword}} F{{parentheses}}: Int = 4
            func H(c: C): Int = c.F{{parentheses}} }
            class D : A() { override {{keyword}} F{{parentheses}}: Bool = true } }{{Main}}
            """,
            $"{error}\n1:{(isMethod ? 20 : 19)}: 'I.F' is declared here");
    }

    /// <summary>
    /// Only the first of two members without <c>override</c> is reported.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int", "func F(): String = \"\"")]
    [InlineData("func F(): Int", "final func F(): Int = 2")]
    [InlineData("func F(): Int", "abstract func F(): String")]
    [InlineData("let F: Int", "let F: String = \"\"")]
    [InlineData("let F: Int", "final let F: Int = 2")]
    [InlineData("let F: Int", "abstract let F: String")]
    public void MemberWithoutOverrideBelowAWrongImplementation_IsNotReported(string ofInterface, string inBase)
    {
        var column = ofInterface.IndexOf('F', StringComparison.Ordinal);
        AssertErrors(
            $"interface I {{ {ofInterface} }}\nabstract class A : I {{\n{inBase} }}\nclass B : A() {{ {ofInterface} = 3 }}\nfunc H(b: B): Int = b.{(ofInterface.Contains('(', StringComparison.Ordinal) ? "F()" : "F")}{Main}",
            $"SILK2122 3:{inBase.IndexOf('F', StringComparison.Ordinal) + 1}: 'F' must be marked 'override' because it overrides 'I.F'\n1:{column + 15}: 'I.F' is declared here");
    }

    /// <summary>
    /// Also where the override in the middle fits the interface member, one below it is not compared with that override.
    /// </summary>
    [Fact]
    public void OverrideBelowOneThatFitsTheInterface_IsNotReportedEither()
        => AssertErrors(
            """
            interface I { func F(): Any }; open class A : I { private func F(): Any = 1
            open class B : A() { override func F(): String = "" }
            class C : B() { private override func F(): String = "" }
            class D : B() { override func F(): Any = 1 } }
            """ + Main,
            "SILK2122 1:64: 'F' must be marked 'override' instead of 'private' because it overrides 'I.F'\n1:20: 'I.F' is declared here");

    /// <summary>
    /// A member whose name is taken still implements the interface member, and is not compared with the overrides below it.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int", "let F: Int = 1; func F(): String = \"\"", "func F(): Int", "SILK2003 2:41: A symbol named 'F' is already defined in this scope")]
    [InlineData("func F(): Int", "let F: Int = 1; override func F(): String = \"\"", "func F(): Int", "SILK2003 2:50: A symbol named 'F' is already defined in this scope")]
    [InlineData("func F(): Int", "let F: Int = 1; func F() = \"\"", "func F(): Int", "SILK2003 2:41: A symbol named 'F' is already defined in this scope")]
    public void ImplementationWhoseNameIsTaken_IsNotComparedWithOverrides(string ofInterface, string inBase, string below, string error)
        => AssertErrors($"interface I {{ {ofInterface} }}\nopen class A : I {{ {inBase} }}\nclass B : A() {{ override {below} = 1 }}\nclass C : A(){Main}", error);

    /// <summary>
    /// A member of an interface that is reported is not compared with those that implement it, and none has to. Neither does one
    /// have to implement the member of the name that the interface inherits.
    /// </summary>
    [Theory]
    [InlineData("func F(): String", "SILK2122 2:24: 'F' must be marked 'override' because it overrides 'I.F'\n1:20: 'I.F' is declared here")]
    [InlineData("let F: Int", "SILK2129 2:23: 'F' would hide the inherited method 'I.F'\n1:20: 'I.F' is declared here")]
    public void InterfaceMemberWithAnError_IsNotComparedWithImplementations(string member, string error)
        => AssertErrors(
            $"interface I {{ func F(): Int }}\ninterface J : I {{ {member} }}\nclass A : J {{ override func F(): Int = 1 }}\nclass B : I, J {{ override func F(): Int = 1 }}\nclass C : J{Main}",
            error);

    /// <inheritdoc cref="InterfaceMemberWithAnError_IsNotComparedWithImplementations"/>
    [Theory]
    [InlineData("let F: Int; func F(): String", "let F: Int = 1", "SILK2003 1:32: A symbol named 'F' is already defined in this scope")]
    [InlineData("func F(): Int; var F: String", "func F(): Int = 1", "SILK2003 1:34: A symbol named 'F' is already defined in this scope")]
    [InlineData("override func F(): String", "func F(): Int = 1", "SILK2124 1:29: 'F' overrides nothing; no base type of 'I' has a member named 'F'")]
    [InlineData("override var F: String", "let F: Int = 1", "SILK2124 1:28: 'F' overrides nothing; no base type of 'I' has a member named 'F'")]
    public void OnlyInterfaceMemberWithAnError_CanBeImplementedWithAnyType(string members, string inClass, string error)
        => AssertErrors($"interface I {{ {members} }}\nclass A : I {{ override {inClass} }}{Main}", error);

    /// <summary>
    /// A class that inherits a member with an error implements the interface member with the one that this should have
    /// overridden.
    /// </summary>
    [Theory]
    [InlineData("open func F(): Int = 1", "func F(): String = \"\"", "func F(): Int", "SILK2122 3:27: 'F' would hide 'Z.F'; give it another name\n2:26: 'Z.F' is declared here")]
    [InlineData("open let F: Int = 1", "let F: String = \"\"", "let F: Int", "SILK2122 3:26: 'F' would hide 'Z.F'; give it another name\n2:25: 'Z.F' is declared here")]
    [InlineData("", "override func F(): String = \"\"", "func F(): Int", "SILK2124 3:36: 'F' overrides nothing; no base type of 'A' has a member named 'F'")]
    public void InheritedMemberWithAnError_IsNotComparedWithTheInterface(string first, string second, string ofInterface, string error)
        => AssertErrors($"interface I {{ {ofInterface} }}\nopen class Z {{ {first} }}\nopen class A : Z() {{ {second} }}\nclass B : A(), I{Main}", error);

    /// <summary>
    /// An abstract member with an error is not missing, and is not compared with the override below it.
    /// </summary>
    [Theory]
    [InlineData("A", "abstract class A : I { abstract let F: String }", "SILK2122 2:37: 'F' must be marked 'override' because it overrides 'I.F'\n1:19: 'I.F' is declared here")]
    [InlineData("F", "abstract class F { abstract let F: String }", "SILK2102 2:33: A member cannot have the name of its type, 'F'")]
    public void AbstractPropertyWithAnError_IsNotMissing(string name, string declaration, string error)
        => AssertErrors(
            $"interface I {{ let F: Int }}\n{declaration}\nclass B : {name}(), I {{ override let F: Int = 1 }}\nclass C : {name}(), I{Main}",
            error);

    /// <summary>
    /// Only a <c>public</c> member implements one of an interface, so a wrong modifier does not make the uses errors.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int", "private override func F(): Int = 1", "a.F()", "SILK2163 2:1: 'F' must be 'public' like 'I.F'\n1:20: 'I.F' is declared here")]
    [InlineData("let F: Int", "private override let F: Int = 1", "a.F", "SILK2163 2:1: 'F' must be 'public' like 'I.F'\n1:19: 'I.F' is declared here")]
    [InlineData("var F: Int", "override var F: Int = 1\nprivate set", "a.F = 1", "SILK2213 3:1: The setter of 'F' must be 'public' like that of 'I.F'; remove 'private'\n1:19: 'I.F' is declared here")]
    [InlineData("let F: Int", "internal override var F: Int = 1\ninternal set", "a.F = 1", "SILK2163 2:1: 'F' must be 'public' like 'I.F'\n1:19: 'I.F' is declared here")]
    public void ImplementationWithAWrongVisibility_CanBeUsed(string ofInterface, string inClass, string use, string error)
        => AssertErrors($"interface I {{ {ofInterface} }}; class A : I {{\n{inClass} }}\nfunc H(a: A) {{ {use} }}{Main}", error);

    /// <summary>
    /// Whatever the order of the declarations is, a wrong member of an interface is the only one that is reported.
    /// </summary>
    [Fact]
    public void InterfaceMemberWithAnError_IsKnownInEveryInterface()
        => AssertErrors(
            """
            interface K : I, J
            interface J : I { func F(): String }
            interface I { func F(): Int }
            class A : J { func F(): Int = 1 }
            """ + Main,
            "SILK2122 2:24: 'F' must be marked 'override' because it overrides 'I.F'\n3:20: 'I.F' is declared here");

    /// <summary>
    /// The setter of an interface property with an error does not say which visibility that of the class has.
    /// </summary>
    [Fact]
    public void SetterOfAnInterfacePropertyWithAnError_IsNotComparedWithImplementations()
        => AssertErrors(
            $"interface I {{ let P: Int }}\ninterface J : I {{ var P: Int }}\nclass A : J {{ override var P: Int = 1\ninternal set }}\nclass B : J {{ override let P: Int = 1 }}{Main}",
            "SILK2122 2:23: 'P' must be marked 'override' because it overrides 'I.P'\n1:19: 'I.P' is declared here");

    /// <summary>
    /// The error in the base class also explains why the override hides its property.
    /// </summary>
    [Fact]
    public void ImplementationBelowAPropertyNamedLikeItsType_DoesNotHideIt()
        => AssertErrors(
            $"interface I {{ let F: Int }}\nopen class F {{ let F: String = \"\" }}\nclass B : F(), I {{ override let F: Int = 1 }}{Main}",
            "SILK2102 2:20: A member cannot have the name of its type, 'F'");

    /// <summary>
    /// The override in the middle is <c>public</c> like the interface method, whatever the one that it overrides says.
    /// </summary>
    [Fact]
    public void OverrideBelowAnImplementationWithAWrongVisibility_IsPublic()
        => AssertErrors(
            $"interface I {{ func F() }}\nopen class A : I {{ internal override func F() {{ }} }}\nopen class B : A() {{ override func F() {{ }} }}\nclass C : B() {{ public override func F() {{ }} }}{Main}",
            "SILK2163 2:20: 'F' must be 'public' like 'I.F'\n1:20: 'I.F' is declared here");

    /// <summary>
    /// The setter of an interface property with a wrong modifier is not compared with those that implement it.
    /// </summary>
    [Theory]
    [InlineData("internal")]
    [InlineData("private")]
    public void SetterOfAnInterfaceWithAModifier_IsNotCompared(string modifier)
        => AssertErrors(
            $"interface I {{ var P: Int\n{modifier} set }}\nclass A : I {{ override var P: Int = 1\nprivate set }}\nclass B : I {{ override var P: Int = 1\ninternal set }}\nclass C : I {{ override var P: Int = 1 }}\nfunc F(i: I) {{ i.P = 2 }}{Main}",
            $"SILK2109 2:1: '{modifier}' does not apply to an interface member");

    /// <summary>
    /// A class that an interface cannot list counts as a supertype of the interface and of those that extend it, together with
    /// its own base classes.
    /// </summary>
    [Fact]
    public void ClassThatAnInterfaceCannotList_IsNotReportedAtConversionsFurtherDown()
        => AssertErrors(
            $"open class B\nopen class R : B()\ninterface All : R\ninterface More : All\nfunc F(a: All, m: More) {{ let b: B = a; let r: R = m; let c: B = m }}{Main}",
            "SILK2221 3:17: 'All' can list only interfaces, and 'R' is not an interface");

    /// <summary>
    /// A type that is not known may declare the operator, except for a struct, which inherits no operator from it.
    /// </summary>
    [Theory]
    [InlineData("interface")]
    [InlineData("struct", "SILK2020 2:18: Operator '+' cannot be applied to operands of type 'T' and 'T'")]
    public void OperatorOfATypeWithAnUnknownSupertype_IsReportedOnlyForAStruct(string kind, params string[] errors)
        => AssertErrors(
            $"{kind} T : Missing\nfunc F(a: T) {{ a + a }}{Main}",
            [$"SILK2014 1:{kind.Length + 6}: The type 'Missing' could not be found", .. errors]);

    /// <summary>
    /// Which visibility the member was meant to have is not known, so the types that it shows are not compared with it.
    /// </summary>
    [Theory]
    [InlineData("func F(h: Hidden)")]
    [InlineData("let F: Hidden")]
    public void InterfaceMemberWithAWrongVisibility_IsNotReportedForTheTypesThatItShows(string member)
        => AssertErrors(
            $"private class Hidden\ninterface I {{ internal {member} }}{Main}",
            "SILK2109 2:15: 'internal' does not apply to an interface member");

    /// <summary>
    /// An override has the visibility of the setter that it overrides, so one that is not <c>public</c> cannot implement
    /// that of an interface, whatever the class declares. An interface property without a setter is implemented.
    /// </summary>
    [Theory]
    [InlineData("open var P: Int = 1\nprotected set", "override var P: Int = 2")]
    [InlineData("open var P: Int = 1\nprotected set", "override var P: Int = 2\nprotected set")]
    [InlineData("open var P: Int = 1\ninternal set", "override var P: Int = 2")]
    [InlineData("open var P: Int = 1\ninternal set", "override var P: Int = 2\ninternal set")]
    [InlineData("abstract var P: Int\nprotected set", "override var P = 2")]
    [InlineData("open var P: Int = 1\nprotected set", "")]
    public void OverrideOfAPropertyWithALessVisibleSetter_ImplementsOnlyOneWithoutASetter(string inBase, string inClass)
        => AssertErrors(
            $"interface I {{ var P: Int }}; interface J {{ let P: Int }}\nclass C : A(), I {{ {inClass} }}\nclass D : A(), J {{ {inClass} }}\nabstract class A {{ {inBase} }}{Main}",
            "SILK2198 2:7: 'C' does not implement 'I.P: Int'");

    /// <inheritdoc cref="OverrideOfAPropertyWithALessVisibleSetter_ImplementsOnlyOneWithoutASetter"/>
    [Theory]
    [InlineData("protected", "SILK2085 5:18: Cannot assign to 'C.P' because its setter is protected")]
    [InlineData("internal")]
    public void OverrideOfAPropertyWithALessVisibleSetter_KeepsItsVisibility(string visibility, params string[] errorsOfUse)
        => AssertErrors(
            $"interface I {{ var P: Int }}\nopen class A {{ open var P: Int = 1\n{visibility} set }}\nclass C(override var P: Int) : A(), I\nfunc F(c: C) {{ c.P = 5 }}{Main}",
            ["SILK2198 4:7: 'C' does not implement 'I.P: Int'", .. errorsOfUse]);

    /// <summary>
    /// A <c>private</c> setter of an <c>open</c> property has been reported, so the override may implement one of an interface.
    /// </summary>
    [Fact]
    public void OverrideOfAPropertyWithAPrivateSetter_IsNotReportedAgain()
        => AssertErrors(
            $"interface I {{ var P: Int }}\nopen class A {{ open var P: Int = 1\nprivate set }}\nclass C : A(), I {{ override var P: Int = 2 }}\nfunc F(c: C) {{ c.P = 5 }}{Main}",
            "SILK2212 3:1: 'open' property 'P' cannot have a 'private' setter");

    /// <summary>
    /// No class can declare a property with the name of a member of <c>Any</c>, so none is told to.
    /// </summary>
    [Theory]
    [InlineData("ToString", "SILK2121 1:19: A property cannot be named 'ToString', because every interface has a member with that name")]
    [InlineData("GetType", "SILK2121 1:19: A property cannot be named 'GetType', because every interface has a member with that name")]
    [InlineData("MemberwiseClone", "SILK2129 1:19: 'MemberwiseClone' would hide the inherited method 'Any.MemberwiseClone'")]
    public void InterfacePropertyNamedLikeAMemberOfAny_IsReportedOnce(string name, string error)
        => AssertErrors($"interface K {{ let {name}: String }}\nclass D : K{Main}", error);

    /// <summary>
    /// A value of an interface that extends two with a member of the same name has both. A call takes the method that fits,
    /// and any other use the property, whichever interface comes first.
    /// </summary>
    [Theory]
    [InlineData("I, J")]
    [InlineData("J, I")]
    public void MemberOfTwoInterfaces_IsTheOneThatTheUseFits(string interfaces)
        => AssertNoDiagnostics(
            $$"""
            interface I { func F(): Int; func G(n: Int): Int; let P: Any; func H(): Any }
            interface J { var F: String; func G(s: String): String; let P: Int; func H(): Int }
            interface Both : {{interfaces}}
            func Use(b: Both) {
                let method: Int = b.F(); let property: String = b.F; b.F = property; b.F += "x"
                let first: Int = b.G(method); let second: String = b.G("x")
                let specific: Int = b.P + b.H()
            }{{Main}}
            """);

    /// <summary>
    /// A use that fits both members is an error, and a conversion to one of the interfaces says which one is meant. An
    /// assignment does not choose the property that has a setter.
    /// </summary>
    [Theory]
    [InlineData("func F(): String", "func F(): Int", "F()")]
    [InlineData("let F: String", "let F: Int", "F")]
    [InlineData("var F: Any", "let F: String", "F")]
    [InlineData("var F: Any", "let F: String", "F = 1")]
    [InlineData("var F: Int", "var F: String", "F += 1")]
    [InlineData("func F(): IFormattable", "func F(): IComparable", "F()")]
    [InlineData("let F: IFormattable", "let F: IComparable", "F")]
    public void MemberOfTwoInterfaces_IsAmbiguous_IfTheUseFitsBoth(string first, string second, string use)
    {
        var interfaces = $"interface I {{ {first} }}\ninterface J {{ {second} }}\ninterface Both : I, J\ninterface More : Both, I";
        var notes = $"\n1:{(first.StartsWith("func", StringComparison.Ordinal) ? 20 : 19)}: 'I.F' is declared here\n2:{(second.StartsWith("func", StringComparison.Ordinal) ? 20 : 19)}: 'J.F' is declared here";
        AssertErrors(
            $"{interfaces}\nfunc Use(b: Both, m: More) {{\nb.{use}\nm.{use} }}{Main}",
            $"SILK2227 6:3: 'F' is ambiguous between 'I.F' and 'J.F'; convert the value to one of these interfaces first{notes}",
            $"SILK2227 7:3: 'F' is ambiguous between 'I.F' and 'J.F'; convert the value to one of these interfaces first{notes}");
        AssertNoDiagnostics($"{interfaces}\nfunc Use(b: Both, m: More) {{ let i: I = b; i.{use}; let j: J = m; j.{(use.Contains('(', StringComparison.Ordinal) ? "F()" : "F")} }}{Main}");
    }

    /// <summary>
    /// A member whose type fits those of all the others is the one that is meant, wherever it comes.
    /// </summary>
    [Theory]
    [InlineData("I, J, K")]
    [InlineData("I, K, J")]
    [InlineData("K, I, J")]
    public void MemberThatFitsAllTheOthers_IsNotAmbiguous(string interfaces)
        => AssertNoDiagnostics(
            $$"""
            interface I { func F(): IFormattable; let P: IFormattable }
            interface J { func F(): IComparable; let P: IComparable }
            interface K { func F(): Version; let P: Version }
            interface All : {{interfaces}}
            func Use(a: All) { let method: Version = a.F(); let property: Version = a.P }{{Main}}
            """);

    /// <summary>
    /// The first two of several are named, and a class that lists interfaces whose members one member can implement has the
    /// same error at a use that fits both, also by the name alone.
    /// </summary>
    [Fact]
    public void AmbiguousMember_IsReportedForSeveralInterfaces_AndInAClass()
        => AssertErrors(
            """
            interface I { func F(): IFormattable; let P: IFormattable }
            interface J { func F(): IComparable; let P: IComparable }
            interface K { func F(): Random }
            interface All : I, J, K
            abstract class C : I, J { func G() {
            F()
            P
            self.P; P() } }
            func Use(a: All) {
            a.F() }
            """ + Main,
            "SILK2227 6:1: 'F' is ambiguous between 'I.F' and 'J.F'; convert the value to one of these interfaces first\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here",
            "SILK2227 7:1: 'P' is ambiguous between 'I.P' and 'J.P'; convert the value to one of these interfaces first\n1:43: 'I.P' is declared here\n2:42: 'J.P' is declared here",
            "SILK2227 8:6: 'P' is ambiguous between 'I.P' and 'J.P'; convert the value to one of these interfaces first\n1:43: 'I.P' is declared here\n2:42: 'J.P' is declared here",
            "SILK2227 8:9: 'P' is ambiguous between 'I.P' and 'J.P'; convert the value to one of these interfaces first\n1:43: 'I.P' is declared here\n2:42: 'J.P' is declared here",
            "SILK2227 10:3: 'F' is ambiguous between 'I.F' and 'J.F'; convert the value to one of these interfaces first\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here");

    /// <summary>
    /// What a class that inherits both members is reported for is not reported again at their uses or on <c>super</c>, which
    /// reaches no implementation of either. The mistakes in the arguments of a call are still reported.
    /// </summary>
    [Fact]
    public void ConflictOfAClass_IsNotReportedAtTheUsesOfItsMembers()
        => AssertErrors(
            $"interface I {{ func F(): Int; let P: Int }}\ninterface J {{ func F(): String; let P: String }}\ninterface Both : I, J\nabstract class C : Both {{ func G() {{ F(); P; self.F(); self.P\nsuper.F()\nsuper<Both>.P\nP(nope)\nself.P(nope)\nC.P(nope) }} }}{Main}",
            "SILK2225 4:20: 'C' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here\n4:20: To have both, implement them explicitly, as 'override func I.F()' and 'override func J.F()'",
            "SILK2225 4:20: 'C' cannot inherit both 'I.P' and 'J.P' because no return type fits both\n1:34: 'I.P' is declared here\n2:37: 'J.P' is declared here\n4:20: To have both, implement them explicitly, as 'override let I.P: Int' and 'override let J.P: String'",
            "SILK2234 5:7: Cannot call 'I.F' with 'super' because it is abstract",
            "SILK2234 6:13: Cannot call 'I.P' with 'super' because it is abstract",
            "SILK2001 7:3: The name 'nope' does not exist in the current context",
            "SILK2001 8:8: The name 'nope' does not exist in the current context",
            "SILK2001 9:5: The name 'nope' does not exist in the current context");

    /// <summary>
    /// Which of the two members the override is meant for is not known, so neither is the one that is left to implement.
    /// </summary>
    [Theory]
    [InlineData("override func F() = \"\"")]
    [InlineData("override func F(): Bool = true")]
    public void ConflictOfAClassWithAnUnclearOverride_HasNoAdvice(string member)
        => AssertErrors(
            $"interface I {{ func F(): Int }}\ninterface J {{ func F(): String }}\nclass C : I, J {{ {member} }}{Main}",
            "SILK2225 3:14: 'C' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here");

    /// <summary>
    /// Which of the two members is meant is not known, so neither is the type of the use.
    /// </summary>
    [Theory]
    [InlineData("I, J", "I", "J")]
    [InlineData("J, I", "J", "I")]
    [InlineData("I, J, K", "I", "J")]
    public void ConflictOfAClass_LeavesTheTypeOfAUseUnknown(string interfaces, string first, string second)
    {
        var (line, other) = first == "I" ? (1, 2) : (2, 1);
        AssertErrors(
            $$"""
            interface I { func F(): Int; let P: Int; let A: Bool }
            interface J { func F(): String; let P: String; let A: A }
            interface K { func F(): Double; var P: Double }
            open class A { class Kind }
            abstract class C : {{interfaces}} {
                func G() {
                    let s: String = P
                    let t: String = F()
                    let n: Int = self.P + self.F()
                    P.Length
                    P = "a"
                    let k: Int = A.Kind()
                }
            }
            abstract class D : C()
            func Use(c: C, d: D) {
                let s: String = c.P
                let n: Int = d.F()
                c.P = true
            }
            """ + Main,
            Conflict("F", 20, 20, "func I.F()", "func J.F()"),
            Conflict("P", 34, 37, "let I.P: Int", "let J.P: String"),
            Conflict("A", 46, 52, "let I.A: Bool", "let J.A: A"));

        string Conflict(string name, int columnInI, int columnInJ, string ofI, string ofJ)
        {
            var (ofFirst, ofSecond) = first == "I" ? (ofI, ofJ) : (ofJ, ofI);
            var (column, otherColumn) = first == "I" ? (columnInI, columnInJ) : (columnInJ, columnInI);
            return $"SILK2225 5:23: 'C' cannot inherit both '{first}.{name}' and '{second}.{name}' because no return type fits both\n{line}:{column}: '{first}.{name}' is declared here\n{other}:{otherColumn}: '{second}.{name}' is declared here\n5:23: To have both, implement them explicitly, as 'override {ofFirst}' and 'override {ofSecond}'";
        }
    }

    /// <summary>
    /// In whatever order a class lists three interfaces, it gets one error for each member, and none for its uses.
    /// <c>K</c> has a type that a member could share with each of the others, or it conflicts with <c>J</c> alone.
    /// </summary>
    [Theory]
    [InlineData("Version", "Random", "IFormattable", "I", "J")]
    [InlineData("Any", "Int", "String", "J", "K")]
    public void ConflictBetweenTwoOfThreeInterfaces_IsReportedOnce(string typeInI, string typeInJ, string typeInK, string one, string other)
    {
        string[] orders = ["I, J, K", "I, K, J", "J, I, K", "J, K, I", "K, I, J", "K, J, I"];
        Assert.All(orders, order =>
        {
            var (first, second) = order.IndexOf(one, StringComparison.Ordinal) < order.IndexOf(other, StringComparison.Ordinal) ? (one, other) : (other, one);
            var column = 20 + order.IndexOf(second, StringComparison.Ordinal);
            AssertErrors(
                $$"""
                interface I { func F(): {{typeInI}}
                let P: {{typeInI}} }
                interface J { func F(): {{typeInJ}}
                let P: {{typeInJ}} }
                interface K { func F(): {{typeInK}}
                let P: {{typeInK}} }
                abstract class C : {{order}} { func G() { let a: Bool = F(); let b: Bool = P; self.P.Missing; self.F().Missing() } }
                abstract class D : C(), K { func H() { let a: Bool = F(); let b: Bool = P } }
                """ + Main,
                Conflict("func", "F", 0, 20, static _ => "()"),
                Conflict("let", "P", 1, 5, type => $": {(type is "I" ? typeInI : type is "J" ? typeInJ : typeInK)}"));

            string Conflict(string keyword, string name, int line, int nameColumn, Func<string, string> rest)
                => $"SILK2225 7:{column}: 'C' cannot inherit both '{first}.{name}' and '{second}.{name}' because no return type fits both\n{LineOf(first) + line}:{nameColumn}: '{first}.{name}' is declared here\n{LineOf(second) + line}:{nameColumn}: '{second}.{name}' is declared here"
                    + $"\n7:{column}: To have both, implement them explicitly, as 'override {keyword} {first}.{name}{rest(first)}' and 'override {keyword} {second}.{name}{rest(second)}'";
        });

        static int LineOf(string type) => 1 + 2 * (type[0] - 'I');
    }

    /// <summary>
    /// A class that can be created is reported for an inherited member whose type does not fit, and the overrides of it in
    /// subclasses are not. An <c>abstract</c> class leaves that to its subclasses.
    /// </summary>
    [Theory]
    [InlineData("open class C : A(), I", Conflict)]
    [InlineData("open class C : A(), I; abstract class E : C()", Conflict, "", "E")]
    [InlineData("abstract class C : A(), I", OfTheOverride)]
    [InlineData("open class C : A()", OfTheOverride, ", I")]
    public void MemberOfABaseClassThatDoesNotFit_IsReportedOnce(string classes, string error, string listed = "", string baseClass = "C")
        => AssertErrors($"interface I {{ func F(): String }}\nopen class A {{ open func F(): Int = 1 }}\n{classes}\nclass D : {baseClass}(){listed} {{\noverride func F(): Int = 2 }}{Main}", error);

    /// <summary>
    /// The same holds for the type and the setter of a property. A class that lists the interface again is checked itself.
    /// </summary>
    [Theory]
    [InlineData("class D : C()")]
    [InlineData("class D : C(), K")]
    [InlineData(
        "class D : C(), I, J",
        "SILK2211 6:14: Property 'P' must be declared with 'var' because 'I.P' has a setter\n1:19: 'I.P' is declared here",
        "SILK2126 7:17: 'Q' returns 'Int', but 'J.Q' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n2:19: 'J.Q' is declared here")]
    [InlineData(
        "class D : C(), Both",
        "SILK2211 6:14: Property 'P' must be declared with 'var' because 'I.P' has a setter\n1:19: 'I.P' is declared here",
        "SILK2126 7:17: 'Q' returns 'Int', but 'J.Q' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n2:19: 'J.Q' is declared here")]
    public void PropertyOfABaseClassThatDoesNotFit_IsReportedOnce(string header, params string[] errors)
        => AssertErrors(
            $"interface I {{ var P: Int }}\ninterface J {{ let Q: String }}\nopen class A {{ open let P: Int = 1; open let Q: Int = 1 }}\nopen class C : A(), I, J\n{header} {{\noverride let P: Int = 2\noverride let Q: Int = 2 }}\ninterface K; interface Both : I, J{Main}",
            [
                "SILK2198 4:12: 'C' does not implement 'I.P: Int'",
                "SILK2225 4:24: 'C' cannot inherit both 'A.Q' and 'J.Q' because no return type fits both\n3:46: 'A.Q' is declared here\n2:19: 'J.Q' is declared here",
                .. errors,
            ]);

    /// <summary>
    /// It makes no difference whether the type of the override is written, except that an error is at the name if it is not.
    /// </summary>
    [Theory]
    [InlineData("class D : C()", false)]
    [InlineData("class D : C(), I", true)]
    public void OverrideBelowAConflict_IsCheckedForAnInterfaceThatItsClassListsAgain(string header, bool isReported)
        => Assert.All([": Int", ""], type => AssertErrors(
            $"interface I {{ func F(): String }}\nopen class A {{ open func F(): Int = 1 }}\nopen class C : A(), I\n{header} {{\noverride func F(){type} = 2 }}{Main}",
            isReported ? [Conflict, OfTheOverride.Replace("5:20", type.Length > 0 ? "5:20" : "5:15", StringComparison.Ordinal)] : [Conflict]));

    /// <summary>
    /// A subclass that lists another interface with the same member is reported for that one, also through an
    /// <c>abstract</c> class.
    /// </summary>
    [Theory]
    [InlineData("class D : C(), K", "SILK2225 5:16: 'D' cannot inherit both 'A.F' and 'K.F' because no return type fits both\n2:26: 'A.F' is declared here\n1:54: 'K.F' is declared here")]
    [InlineData("abstract class B : C(), K; class D : B()", "SILK2198 5:34: 'D' does not implement 'K.F(): String'")]
    public void SubclassBelowAConflict_IsReportedForAnotherInterfaceThatItLists(string subclasses, string error)
        => AssertErrors(
            $"interface I {{ func F(): String }}; interface K {{ func F(): String }}\nopen class A {{ open func F(): Int = 1 }}\nopen class C : A(), I\n\n{subclasses}{Main}",
            Conflict,
            error);

    /// <summary>
    /// A class gets one error for an inherited member, however many interface members it does not fit. Other names and
    /// overloads have their own.
    /// </summary>
    [Fact]
    public void InheritedMemberThatFitsNoneOfSeveralInterfaces_IsReportedOnce()
        => AssertErrors(
            """
            interface I { func F(): String; func F(n: Int): String; let P: String; func H(): String }
            interface J { func F(): String; var P: String }
            open class A { func F(): Int = 1; func F(n: Int): Int = n; let P: Int = 1; func H(): Int = 1 }
            class C : A(), I, J
            """ + Main,
            "SILK2225 4:16: 'C' cannot inherit both 'A.F' and 'I.F' because no return type fits both\n3:21: 'A.F' is declared here\n1:20: 'I.F' is declared here",
            "SILK2225 4:16: 'C' cannot inherit both 'A.F' and 'I.F' because no return type fits both\n3:40: 'A.F' is declared here\n1:38: 'I.F' is declared here",
            "SILK2225 4:16: 'C' cannot inherit both 'A.P' and 'I.P' because no return type fits both\n3:64: 'A.P' is declared here\n1:61: 'I.P' is declared here",
            "SILK2225 4:16: 'C' cannot inherit both 'A.H' and 'I.H' because no return type fits both\n3:81: 'A.H' is declared here\n1:77: 'I.H' is declared here");

    /// <summary>
    /// The base class is reported for the member that it lacks, which says nothing about the type of the one in the subclass.
    /// </summary>
    [Fact]
    public void ImplementationBelowAClassThatLacksIt_IsStillCheckedForItsType()
        => AssertErrors(
            $"interface I {{ func F(): String }}\nopen class C : I\nclass D : C() {{\noverride func F(): Int = 2 }}{Main}",
            "SILK2198 2:12: 'C' does not implement 'I.F(): String'",
            "SILK2126 4:20: 'F' returns 'Int', but 'I.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n1:20: 'I.F' is declared here");

    /// <summary>
    /// Other overloads, and the members of a base class, are known although two members of interfaces are in conflict.
    /// </summary>
    [Fact]
    public void ConflictOfInterfaceMembers_SaysNothingAboutOtherMembers()
        => AssertErrors(
            """
            interface I { func F(): Int; func F(n: Int): Int; let P: Int }
            interface J { func F(): String; let P: String }
            open class A { let P: Int = 1 }
            abstract class C : A(), I, J {
                func G() {
                    let a: Bool = F()
                    let b: Bool = F(1)
                    let c: Bool = P
                }
            }
            """ + Main,
            "SILK2225 4:28: 'C' cannot inherit both 'I.F' and 'J.F' because no return type fits both\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here\n4:28: To have both, implement them explicitly, as 'override func I.F()' and 'override func J.F()'",
            "SILK2225 4:28: 'C' cannot inherit both 'I.P' and 'J.P' because no return type fits both\n1:55: 'I.P' is declared here\n2:37: 'J.P' is declared here\n4:28: To have both, implement them explicitly, as 'override let I.P: Int' and 'override let J.P: String'",
            "SILK2009 7:23: Cannot convert type 'Int' to 'Bool'",
            "SILK2009 8:23: Cannot convert type 'Int' to 'Bool'");

    /// <summary>To compare the declarations of a method takes their types, and one may be being inferred from the body with the call.</summary>
    [Fact]
    public void CallThatNeverChooses_InfersNoTypeOfACandidate()
        => AssertErrors(
            """
            interface A { func F(x: Int = 1) = H(x, null) }
            interface B { func F(x: Int = 2): Int }
            interface J : A, B
            func H(x: Int, j: J?) = if (j != null) { j.F(x) { 1 } } else { 1 }
            """ + Main,
            "SILK2015 4:49: A trailing lambda is not yet supported by the compiler",
            "SILK2267 3:18: 'J' inherits 'F' from both 'A' and 'B'; override it to choose one\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here");

    private const string Conflict =
        "SILK2225 3:21: 'C' cannot inherit both 'A.F' and 'I.F' because no return type fits both\n2:26: 'A.F' is declared here\n1:20: 'I.F' is declared here";

    private const string OfTheOverride =
        "SILK2126 5:20: 'F' returns 'Int', but 'I.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n1:20: 'I.F' is declared here";

    /// <summary>
    /// A member that has been reported, or whose type has, does not make the uses ambiguous.
    /// </summary>
    [Theory]
    [InlineData("interface I { func F(): Int }\ninterface J : I { func F(): String }", "SILK2122 2:24: 'F' must be marked 'override' because it overrides 'I.F'\n1:20: 'I.F' is declared here")]
    [InlineData("interface X : Missing; interface I { func F(): X }\ninterface J { func F(): IFormattable }", "SILK2014 1:15: The type 'Missing' could not be found")]
    [InlineData("interface I { func F(): Unknown }\ninterface J { func F(): String }", "SILK2014 1:25: The type 'Unknown' could not be found")]
    [InlineData("interface I { func F(): List<Int> }\ninterface J { func F(): String }", "SILK2015 1:25: A generic type is not yet supported by the compiler")]
    public void MemberWithAnError_IsNotAmbiguous(string interfaces, string error)
    {
        AssertErrors($"{interfaces}\ninterface Both : I, J\nfunc Use(b: Both) {{ b.F() }}{Main}", error);
        AssertErrors($"{interfaces}\ninterface Both : J, I\nfunc Use(b: Both) {{ b.F() }}{Main}", error);
    }

    /// <inheritdoc cref="MemberWithAnError_IsNotAmbiguous"/>
    [Theory]
    [InlineData("let")]
    [InlineData("var")]
    public void PropertyWithAnUnknownType_IsNotAmbiguous(string keyword)
        => AssertErrors(
            $"interface I {{ func F(): Unknown; {keyword} P: Unknown }}\ninterface J {{ func F(): String; {keyword} P: String }}\ninterface Both : I, J\nabstract class C : I, J {{ func G() {{ F(); P; self.P }} }}\nfunc Use(b: Both) {{ b.F(); b.P }}{Main}",
            "SILK2014 1:25: The type 'Unknown' could not be found",
            "SILK2014 1:41: The type 'Unknown' could not be found");

    /// <summary>
    /// A property used through the type needs a value first, and the one of the base class comes before those of interfaces.
    /// </summary>
    [Theory]
    [InlineData("interface Both : I, J; func Use() { Both.P }", "SILK2067 3:42: 'Both.P' is not static; use it through a value of type 'Both'")]
    [InlineData("open class A { let P: Int = 1 }; abstract class C : A(), J { func G() { P; self.P } }")]
    public void PropertyThatIsNotAmbiguous_IsNotReportedAsSuch(string declarations, params string[] errors)
        => AssertErrors($"interface I {{ let P: Int }}\ninterface J {{ let P: String }}\n{declarations}{Main}", errors);

    /// <summary>
    /// The message tells two interfaces of the same name apart.
    /// </summary>
    [Fact]
    public void AmbiguousMemberOfInterfacesWithTheSameName_NamesTheTypesAroundThem()
        => AssertErrors(
            $"class A {{ interface I {{ func F(): Int }} }}\nclass B {{ interface I {{ func F(): String }} }}\ninterface Both : A.I, B.I\nfunc Use(b: Both) {{ b.F() }}{Main}",
            "SILK2227 4:23: 'F' is ambiguous between 'A.I.F' and 'B.I.F'; convert the value to one of these interfaces first\n1:30: 'A.I.F' is declared here\n2:30: 'B.I.F' is declared here");

    /// <summary>
    /// Overloads that would be ambiguous between unrelated interfaces are not where one interface extends the other, and are
    /// again where the second is also there through an interface that is not extended.
    /// </summary>
    [Theory]
    [InlineData("C : L")]
    [InlineData("C : I, L")]
    [InlineData("C : Low")]
    [InlineData("C : L, J", "SILK2056 6:20: The call to 'L.F' is ambiguous between 2 overloads\n2:24: Candidate: L.F(a: String, b: Any)\n1:20: Candidate: I.F(a: Any, b: String)")]
    public void OverloadsOfAnExtendingInterface_AreNotAmbiguousWithTheOthers(string header, params string[] errors)
        => AssertErrors(
            $$"""
            interface I { func F(a: Any, b: String) }
            interface L : I { func F(a: String, b: Any) }
            interface Low : L
            interface J { func F(a: Any, b: String) }
            abstract class {{header}}
            func Use(c: C) { c.F("", "") }
            func Main() { }
            """,
            errors);

    /// <summary>
    /// A method that several interfaces declare stays one method where only one of them is extended, so a call takes the return
    /// type that fits all the declarations, and is an error where there is none or where their default values differ.
    /// </summary>
    [Theory]
    [InlineData("x: Int): Dog", "x: Int): Animal", "SILK2009 6:32: Cannot convert type 'Dog' to 'Bool'")]
    [InlineData("x: Int): Animal", "x: Int): Dog", "SILK2009 6:32: Cannot convert type 'Dog' to 'Bool'")]
    [InlineData("x: Int): Int", "x: Int): String", "SILK2227 6:34: 'F' is ambiguous between 'A.F' and 'B.F'; convert the value to one of these interfaces first\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here")]
    [InlineData("x: Int, y: Int = 1): Bool", "x: Int, y: Int = 2): Bool", "SILK2227 6:34: 'F' is ambiguous between 'A.F' and 'B.F'; convert the value to one of these interfaces first\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here")]
    public void MethodOfSeveralInterfaces_StaysOneMethod(string first, string second, string error)
        => AssertErrors(
            $$"""
            interface A { func F({{first}} }
            interface B { func F({{second}} }
            interface L : A { func F(x: Long): String }
            interface K : L, B
            open class Animal; class Dog : Animal()
            func Use(k: K) { let n: Bool = k.F(1) }
            func Main() { }
            """,
            error);

    /// <summary>
    /// The names of each declaration work in a call of a method that several interfaces declare, but not together. The call has
    /// the return type that fits them all, and an omitted argument the value of the only declaration that has one.
    /// </summary>
    [Theory]
    [InlineData("x: Int, y: Int): Animal", "a: Int, b: Int): Dog", "x: 1, y: 2", "SILK2009 5:32: Cannot convert type 'Dog' to 'Bool'")]
    [InlineData("x: Int, y: Int): Dog", "a: Int, b: Int): Animal", "b: 1, a: 2", "SILK2009 5:32: Cannot convert type 'Dog' to 'Bool'")]
    [InlineData("x: Int, y: Int = 1): Bool", "a: Int, b: Int): Bool", "a: 1")]
    [InlineData("x: Int, y: Int): Bool", "a: Int, b: Int = 1): Bool", "x: 1")]
    [InlineData("x: Int, y: Int = 1): Bool", "a: Int, b: Int = 2): Bool", "a: 1")]
    [InlineData("x: Int, y: Int = 1): Bool", "a: Int, b: Int = 2): Bool", "b: 1, a: 2")]
    [InlineData("x: Int, y: Int): Bool", "a: Int, b: Int): String", "x: 1, y: 2")]
    [InlineData("x: Int, y: Int): Bool", "a: Int, b: Int): Bool", "x: 1, b: 2", "SILK2047 5:42: 'A.F' has no parameter named 'b'")]
    [InlineData("x: Int, y: Int): Bool", "a: Int, b: Int): Bool", "a: 1, c: 2", "SILK2047 5:42: 'B.F' has no parameter named 'c'")]
    [InlineData("x: Int, y: Int): Bool", "a: Int, b: Int): Bool", "a: 1", "SILK2050 5:40: No argument for parameter 'b' of 'B.F'")]
    [InlineData("x: Int, y: Int): Bool", "a: Int, b: Int): Bool", "a: 1, b: \"\"", "SILK2007 5:45: Argument for parameter 'b' of 'B.F': cannot convert type 'String' to 'Int'")]
    public void MethodOfSeveralInterfaces_HasTheParameterNamesOfEach(string first, string second, string arguments, params string[] errors)
        => AssertErrors(
            $$"""
            interface A { func F({{first}} }
            interface B { func F({{second}} }
            interface K : A, B
            open class Animal; class Dog : Animal()
            func Use(k: K) { let n: Bool = k.F({{arguments}}) }
            func Main() { }
            """,
            errors);

    /// <summary>
    /// Where the type of no declaration fits all the others, the name of a parameter says which one is meant, also when the type
    /// of another declaration would fit that one.
    /// </summary>
    [Theory]
    [InlineData("A, B, C")]
    [InlineData("C, B, A")]
    public void ParameterName_ChoosesAmongDeclarationsOfWhichNoneFitsAll(string interfaces)
        => AssertErrors(
            $$"""
            open class Animal; class Dog : Animal(); class Cat : Animal()
            interface A { func F(p: Int): Animal }
            interface B { func F(q: Int): Dog }
            interface C { func F(r: Int): Cat }
            interface K : {{interfaces}}
            func Use(k: K) {
                let a: Bool = k.F(p: 1)
                let b: Bool = k.F(q: 1)
                let c: Bool = k.F(r: 1)
            }
            func Main() { }
            """,
            "SILK2009 7:19: Cannot convert type 'Animal' to 'Bool'",
            "SILK2009 8:19: Cannot convert type 'Dog' to 'Bool'",
            "SILK2009 9:19: Cannot convert type 'Cat' to 'Bool'");

    /// <summary>
    /// An ambiguous call names two declarations whose types do not fit each other.
    /// </summary>
    [Fact]
    public void AmbiguousCallOfThreeDeclarations_NamesTheTwoThatDoNotFit()
        => AssertErrors(
            $$"""
            open class Animal; class Dog : Animal(); class Cat : Animal()
            interface A { func F(p: Int): Animal }
            interface B { func F(q: Int): Dog }
            interface C { func F(r: Int): Cat }
            interface K : A, B, C
            func Use(k: K) { k.F(1) }{{Main}}
            """,
            "SILK2227 6:20: 'F' is ambiguous between 'B.F' and 'C.F'; convert the value to one of these interfaces first\n3:20: 'B.F' is declared here\n4:20: 'C.F' is declared here");

    /// <summary>
    /// A class that has been reported for two methods that it cannot inherit together is not reported again at a call that uses the
    /// parameter name of either.
    /// </summary>
    [Fact]
    public void ParameterNamesOfMethodsInConflict_AreNotReported()
        => AssertErrors(
            $"interface A {{ func F(x: Int): Int }}\ninterface B {{ func F(y: Int): String }}\nabstract class C : A, B\nfunc Use(c: C) {{ c.F(x: 1); c.F(y: 1) }}{Main}",
            "SILK2225 3:23: 'C' cannot inherit both 'A.F' and 'B.F' because no return type fits both\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here\n3:23: To have both, implement them explicitly, as 'override func A.F(x: Int)' and 'override func B.F(y: Int)'");

    /// <summary>
    /// A name that the declarations have in different places does not say which parameter is meant, unless only one of the places
    /// fits the call.
    /// </summary>
    [Theory]
    [InlineData("a: Int, b: Int", "b: Int, a: Int", "a: 1, b: 2", IsAmbiguousByName)]
    [InlineData("a: Int, b: Int", "b: Int, a: Int", "b: 1, a: 2", IsAmbiguousByName)]
    [InlineData("a: Int, b: Int, c: Int = 1", "b: Int, a: Int, c: Int = 2", "b: 1, a: 2, c: 3", IsAmbiguousByName)]
    [InlineData("a: Int, b: Int", "b: Int, a: Int", "1, b: 2")]
    [InlineData("a: Int, b: String", "b: Int, a: String", "a: 1, b: \"\"")]
    [InlineData("a: Int, b: String", "b: Int, a: String", "a: \"\", b: 1")]
    public void ParameterNameInDifferentPlaces_IsAmbiguousWhereBothFit(string first, string second, string arguments, params string[] errors)
        => AssertErrors(
            $"interface A {{ func F({first}) }}\ninterface B {{ func F({second}) }}\ninterface K : A, B\nfunc Use(k: K) {{ k.F({arguments}) }}{Main}",
            errors);

    private const string IsAmbiguousByName =
        "SILK2227 4:20: 'F' is ambiguous between 'A.F' and 'B.F'; convert the value to one of these interfaces first\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here";

    /// <summary>
    /// Several default values are ambiguous also where they belong to a declaration that cannot be called because of its type, and
    /// where the names are those of one without any.
    /// </summary>
    [Theory]
    [InlineData("k.F(1)", "SILK2227 6:20: 'F' is ambiguous between 'B.F' and 'A.F'; convert the value to one of these interfaces first\n2:20: 'B.F' is declared here\n1:20: 'A.F' is declared here")]
    [InlineData("k.F(p: 1)", "SILK2227 6:20: 'F' is ambiguous between 'A.F' and 'B.F'; convert the value to one of these interfaces first\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here")]
    [InlineData("k.F(p: true ? 1 : 2)", "SILK2227 6:20: 'F' is ambiguous between 'A.F' and 'B.F'; convert the value to one of these interfaces first\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here")]
    [InlineData("k.F(x: 1); k.F(a: 1); k.F(1, 2); k.F(p: 1, q: 2)")]
    public void SeveralDefaultValues_AreAmbiguousUnlessTheNamesChoose(string use, params string[] errors)
        => AssertErrors(
            $$"""
            interface A { func F(x: Int, y: Int = 1): Animal }
            interface B { func F(a: Int, b: Int = 2): Dog }
            interface C { func F(p: Int, q: Int): Dog }
            interface K : A, B, C
            open class Animal; class Dog : Animal()
            func Use(k: K) { {{use}} }
            func Main() { }
            """,
            errors);

    /// <summary>
    /// A call on <c>super</c> of an abstract method is not reported where the type of a parameter is not known.
    /// </summary>
    [Theory]
    [InlineData("abstract class P : A")]
    [InlineData("interface P : A")]
    [InlineData("interface B : A\nabstract class P : B")]
    public void SuperCallOfAnAbstractMethodWithAnUnknownParameterType_IsNotReported(string type)
        => AssertErrors(
            $"interface A {{ func F(x: Undefd) }}\n{type} {{ func T() {{ super.F(1) }} }}{Main}",
            "SILK2014 1:25: The type 'Undefd' could not be found");

    /// <summary>
    /// The names that an override in an interface replaces do not work through it, but those of an unrelated interface do.
    /// A class has only the names of the member that implements the method.
    /// </summary>
    [Theory]
    [InlineData("k.F(n: 1); k.F(y: 1)")]
    [InlineData("k.F(x: 1)", "SILK2047 6:28: 'Low.F' has no parameter named 'x'")]
    [InlineData("c.F(own: 1)")]
    [InlineData("c.F(n: 1)", "SILK2047 6:28: 'C.F' has no parameter named 'n'")]
    [InlineData("c.F(y: 1)", "SILK2047 6:28: 'C.F' has no parameter named 'y'")]
    public void ParameterNames_AreThoseOfTheMostDerivedDeclarations(string use, params string[] errors)
        => AssertErrors(
            $$"""
            interface A { func F(x: Int) }
            interface Low : A { override func F(n: Int) }
            interface B { func F(y: Int) }
            interface K : Low, B
            class C : K { override func F(own: Int) { } }
            func Use(k: K, c: C) { {{use}} }
            func Main() { }
            """,
            errors);

    /// <summary>
    /// Whether an overload whose parameter type is not known fits is not known either, so nothing follows from the choice.
    /// </summary>
    [Fact]
    public void OverloadOfAnExtendingInterfaceWithAnUnknownType_DoesNotDecideTheCall()
        => AssertErrors(
            $"interface I {{ func F(x: Int): Int = 1 }}\ninterface L : I {{ func F(x: Unknown): String = \"L\" }}\nclass C : L\nfunc Use() {{ let n: Int = C().F(1) }}{Main}",
            "SILK2014 2:29: The type 'Unknown' could not be found");

    /// <summary>
    /// Two defaults with the same parameters are ambiguous on <c>super</c>, also where an interface that extends one of them has
    /// an overload that fits.
    /// </summary>
    [Theory]
    [InlineData("class C : L, B", "'A.F' or 'B.F'; name one with 'super<L>' or 'super<B>'", "1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here")]
    [InlineData("struct C : B, L", "'B.F' or 'A.F'; name one with 'super<B>' or 'super<L>'", "2:20: 'B.F' is declared here\n1:20: 'A.F' is declared here")]
    [InlineData("interface C : L, B", "'A.F' or 'B.F'; name one with 'super<L>' or 'super<B>'", "1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here")]
    public void SeveralDefaultsOnSuper_AreAmbiguousBesideAnExtendingInterface(string header, string defaults, string notes)
        => AssertErrors(
            $$"""
            interface A { func F(x: Int): String = "A" }
            interface B { func F(x: Int): String = "B" }
            interface L : A { func F(x: Long): String = "L" }
            {{header}} {
                override func F(x: Int): String = super.F(1)
            }
            func Main() { }
            """,
            $"SILK2269 5:45: 'super.F' could mean {defaults}\n{notes}");

    /// <summary>
    /// Overloads of two interfaces are ambiguous as those of one type are.
    /// </summary>
    [Fact]
    public void OverloadsOfTwoInterfaces_CanBeAmbiguousForACall()
        => AssertErrors(
            $"interface I {{ func F(a: Any, b: String) }}\ninterface J {{ func F(a: String, b: Any) }}\ninterface Both : I, J\nfunc Use(b: Both) {{ b.F(\"\", 1); b.F(\"\", \"\") }}{Main}",
            "SILK2056 4:35: The call to 'I.F' is ambiguous between 2 overloads\n1:20: Candidate: I.F(a: Any, b: String)\n2:20: Candidate: J.F(a: String, b: Any)");

    /// <summary>
    /// A type that is not known may have another overload, also one with a default body that a struct gets.
    /// </summary>
    [Theory]
    [InlineData("interface T : I { func F(n: Int) }")]
    [InlineData("struct T : I { func F(n: Int) { } }")]
    [InlineData("struct T : Missing { func F(n: Int) { } }", "SILK2014 2:12: The type 'Missing' could not be found")]
    [InlineData("interface T : I { func F(n: Int) }; interface A; interface B; class P : A, B; interface K { func F(a: A); func F(b: B) }; func G(t: T, p: P) { if t is K { t.F(p) } }")]
    [InlineData("interface T : I { func F(n: Int); func F(b: Bool) }; func G(t: T) { t.F(true ? (true ? 1 : \"a\") : .X) }")]
    [InlineData("interface K { func F(d: Int) }; interface T : K, I; func G(t: T) { t.F(.Parse(1)) }")]
    [InlineData("interface H : I { let F: Int }; interface K { func F(n: Int) }; interface T : K, H; func G(t: T) { t.F(true ? \"a\" : \"b\"); t.F(.Nope) }")]
    public void CallOfAMethodOfATypeWithAnUnknownSupertype_IsNotReported(string declaration, params string[] errors)
        => AssertErrors(
            $"interface I : Missing\n{declaration}\nfunc Use(t: T) {{ t.F(\"a\"); t.F() }}{Main}",
            ["SILK2014 1:15: The type 'Missing' could not be found", .. errors]);

    // ---- Constructors ----

    private const string NoBaseClass = "'C' has no base class whose constructor 'super(...)' could call";
    private const string OutsideHeader = "A base constructor is called in the header of a constructor: 'init(...) : super(...)'";

    /// <summary>
    /// Only the base class has a constructor to call, whatever the class lists before or after it.
    /// </summary>
    [Theory]
    [InlineData("abstract class C : A, I { init() : super(1) { } }")]
    [InlineData("abstract class C : I, A { init() : super(1) { }; init(n: Int) : self() { } }")]
    [InlineData("abstract class C : I { init() { } }")]
    [InlineData("abstract class C : I, A { init() { } }", "SILK2244 3:27: The constructor must have ': super(...)' because 'A' has no accessible constructor without arguments")]
    [InlineData("abstract class C : I, A(1) { init() { } }", "SILK2240 3:23: 'C' calls its base constructor with ': super(...)'; list 'A' without parentheses")]
    [InlineData("abstract class C : I { init() : super() { } }", $"SILK2243 3:33: {NoBaseClass}")]
    [InlineData("abstract class C(n: Int) : I { init() : super() { } }", $"SILK2243 3:41: {NoBaseClass}")]
    [InlineData("abstract class C : Missing, I { init() : super(1) { } }", "SILK2014 3:20: The type 'Missing' could not be found")]
    [InlineData("abstract class C : I, A { init() { super.init(1) } }", $"SILK2241 3:42: {OutsideHeader}")]
    [InlineData("abstract class C : I, A { init() { super<I>.init(1) } }", $"SILK2241 3:45: {OutsideHeader}")]
    [InlineData("abstract class C : I, A(1) { func G() { super<I>.init(1) } }", $"SILK2241 3:50: A base constructor is called only in the header of a constructor or a class; write 'super.' and a member to use one of the base class")]
    [InlineData("abstract class C : I { init() { super.init() } }", $"SILK2243 3:39: 'C' has no base class whose constructor 'super(...)' could call")]
    [InlineData("interface C : I { init() : super() { } }", "SILK2224 3:19: An interface cannot have a constructor")]
    public void ConstructorOfAClassWithInterfaces_CallsThatOfTheBaseClass(string declaration, params string[] errors)
        => AssertErrors($"interface I {{ func F(): Int; let P: Int }}\nopen class A(n: Int)\n{declaration}{Main}", errors);
}
