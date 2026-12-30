using Silk.Compiler.Binding;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The base class in the header of a class, and what a class inherits from it.
/// </summary>
public sealed class BinderInheritanceTests
{
    [Theory]
    [InlineData("open")]
    [InlineData("abstract")]
    public void OpenOrAbstractClass_CanBeExtended(string modifier)
        => AssertNoDiagnostics($"{modifier} class A(let N: Int)\nclass B : A(1)\nfunc Main() {{ let a: A = B(); a.N + B().N }}");

    [Theory]
    [InlineData("")]
    [InlineData("final ")]
    [InlineData("public ")]
    public void OtherClass_CannotBeExtended(string modifiers)
        => AssertErrors(
            $"{modifiers}class A\nclass B : A()\nfunc Main() {{ B().Missing; let a: A = B() }}",
            $"SILK2186 2:11: Class 'A' is final and cannot be extended; declare it 'open'{(modifiers == "final " ? " instead of 'final'" : "")} to allow subclasses");

    /// <summary>
    /// A class with an abstract member is meant to be <c>abstract</c>, and could then be extended, have <c>open</c> members and
    /// leave out those of its interfaces.
    /// </summary>
    [Theory]
    [InlineData("abstract func F()", "override func F() { }")]
    [InlineData("abstract let F: Int", "override let F: Int = 1")]
    [InlineData("abstract var F: Int", "override var F: Int = 1")]
    [InlineData("abstract func F(); open func G() { }", "override func F() { }; override func G() { }")]
    [InlineData("abstract func F()", "override func F() { }; override func H() { }", " : I")]
    [InlineData("abstract func F()", "")]
    public void ClassWithAnAbstractMember_IsReportedOnlyForThat(string inBase, string inSubclass, string interfaces = "")
        => AssertErrors(
            $"interface I {{ func H() }}\nclass A{interfaces} {{\n{inBase} }}\nclass B : A() {{ {inSubclass} }}\nfunc Main() {{ B().F }}",
            "SILK2193 3:1: 'F' is 'abstract', but class 'A' is not; declare the class 'abstract'");

    [Theory]
    [InlineData("abstract class C { abstract func F() }")]
    [InlineData("func F() { }")]
    public void ClassWithoutAnAbstractMember_CannotBeExtended(string member)
        => AssertErrors(
            $"class A {{ {member} }}\nclass B : A()\nfunc Main() {{ }}",
            "SILK2186 2:11: Class 'A' is final and cannot be extended; declare it 'open' to allow subclasses");

    /// <summary>
    /// A class that leaves out a member may be meant to be <c>abstract</c>, and could then be extended and have <c>open</c>
    /// members, so only what it leaves out is reported.
    /// </summary>
    [Theory]
    [InlineData("class C : R() { override func F() { } }")]
    [InlineData("class C : R() { override func F() { }; override func G() { } }; class D : R() { override func F() { } }", "open func G() { }; open let P: Int = 1")]
    [InlineData("class C : R() { }")]
    [InlineData("class C", "open func G() { }")]
    [InlineData("class M : R() { open func H() { } }; class C : M() { override func F() { } }")]
    [InlineData("open class M : R(); class N : M(); class C : N() { override func F() { } }")]
    [InlineData("abstract class M : R() { abstract override func F() }; class N : M(); class C : N() { override func F() { } }")]
    [InlineData("class M : R() { func F(n: Int) { }; open func H() { } }; class C : M() { override func F() { } }")]
    [InlineData("interface J { func H() }; class M : R(), J { override func F() { } }; class C : M() { override func H() { } }")]
    public void ClassThatLeavesOutAMember_IsReportedOnlyForThat(string others, string members = "")
    {
        AssertErrors(
            $"{others}; abstract class A {{ abstract func F() }}\nclass R : A() {{ {members} }}\nfunc Main() {{ }}",
            "SILK2198 2:7: 'R' does not implement 'A.F()'");
        AssertErrors(
            $"{others}; interface A {{ func F() }}\nclass R : A {{ {members} }}\nfunc Main() {{ }}",
            "SILK2198 2:7: 'R' does not implement 'A.F()'");
    }

    /// <summary>
    /// An <c>open</c> member of a class that cannot be extended is not known, also where only the member that the class leaves out is
    /// reported, so nothing is reported about its uses.
    /// </summary>
    [Theory]
    [InlineData("class R : A() { open func G(n: Int) { } }", "R().G(\"\")")]
    [InlineData("class R : A() { open let G: Int = 1 }", "let g: String = R().G")]
    [InlineData("class R(open let G: Int) : A()", "let g: String = R(1).G")]
    public void OpenMemberOfAClassThatLeavesOutAMember_IsNotKnown(string types, string use)
        => AssertErrors(
            $"{types}\nabstract class A {{ abstract func F() }}\nfunc Main() {{ {use} }}",
            "SILK2198 1:7: 'R' does not implement 'A.F()'");

    /// <summary>
    /// A class that cannot be extended is no base class, so it is not compared with the visibility of the class that lists it.
    /// </summary>
    [Fact]
    public void FinalClassThatIsLessVisible_IsReportedOnlyBecauseItCannotBeExtended()
        => AssertErrors(
            "class A\npublic class B : A()\nfunc Main() { }",
            "SILK2186 2:18: Class 'A' is final and cannot be extended; declare it 'open' to allow subclasses");

    /// <summary>
    /// A class below one that leaves out a member may leave it out as well, also where that one can be extended.
    /// </summary>
    [Fact]
    public void ClassBelowAnOpenOneThatLeavesOutAMember_MayBeAbstract()
        => AssertErrors(
            """
            abstract class A { abstract func F(); abstract let P: Int }
            open class R : A()
            class M : R() { override func F() { } }
            class C : M() { override let P: Int = 1 }
            func Main() { }
            """,
            "SILK2198 2:12: 'R' does not implement 'A.F()' and 'A.P: Int'");

    /// <summary>
    /// A class that is marked <c>final</c>, or that is not below one that leaves out a member, is not meant to be
    /// <c>abstract</c>.
    /// </summary>
    [Fact]
    public void FinalOrOtherClass_CannotBeExtendedBesideOneThatLeavesOutAMember()
        => AssertErrors(
            """
            abstract class A { abstract func F() }
            final class R : A() {
                open func G() { }
            }
            class S : R() { override func F() { } }
            class T : S()
            class U : A()
            class V : A() { override func F() { } }
            class W : V()
            func Main() { }
            """,
            "SILK2186 5:11: Class 'R' is final and cannot be extended; declare it 'open' instead of 'final' to allow subclasses",
            "SILK2186 6:11: Class 'S' is final and cannot be extended; declare it 'open' to allow subclasses",
            "SILK2186 9:11: Class 'V' is final and cannot be extended; declare it 'open' to allow subclasses",
            "SILK2192 3:5: 'G' is 'open', but class 'R' cannot be extended; declare the class 'open' instead of 'final'",
            "SILK2198 2:13: 'R' does not implement 'A.F()'",
            "SILK2198 7:7: 'U' does not implement 'A.F()'");

    [Theory]
    [InlineData("open final", "1:6: 'open' and 'final' cannot be combined")]
    [InlineData("open abstract", "1:6: 'open' and 'abstract' cannot be combined")]
    [InlineData("final abstract", "1:7: 'final' and 'abstract' cannot be combined")]
    public void OpenFinalAndAbstract_CannotBeCombined(string modifiers, string error)
        => AssertErrors($"{modifiers} class A\nfunc Main() {{ }}", $"SILK2162 {error}");

    /// <summary>
    /// The base class of a class is at least as visible as the class.
    /// </summary>
    [Theory]
    [InlineData("public class B : A()", "SILK2187 2:18: Cannot extend 'A' because it is less visible than 'B'")]
    [InlineData("public class B : A { init() : super() { } }", "SILK2187 2:18: Cannot extend 'A' because it is less visible than 'B'")]
    [InlineData("class O { protected open class N; class M : N() }", "SILK2187 2:45: Cannot extend 'N' because it is less visible than 'M'")]
    [InlineData("class B : A()")]
    [InlineData("public class O { private class N : A() }")]
    public void BaseClass_IsAsVisibleAsTheClass(string declaration, params string[] errors)
        => AssertErrors($"open class A\n{declaration}\nfunc Main() {{ }}", errors);

    /// <summary>
    /// An object converts to its base classes and interfaces wherever a value is expected. The bound tree says
    /// so with a conversion that keeps the type of the object.
    /// </summary>
    [Theory]
    [InlineData("A")]
    [InlineData("I")]
    public void Object_ConvertsToItsBaseTypes(string type)
    {
        var conversion = Assert.IsType<BoundConversionExpression>(Assert.IsType<BoundVariableDeclaration>(MainOf(AssertNoDiagnostics(
            $$"""
            interface I
            open class A : I
            open class B : A()
            class C : B()
            class Holder(var P: {{type}} = C())
            func Take(x: {{type}} = C()) { }
            func Give(): {{type}} = C()
            func Return(): {{type}} { return C() }
            func Main() {
                Take(C()); Holder(C()).P = C(); var v: {{type}} = B(); v = C()
                let x: {{type}} = C()
            }
            """)).Statements[^1]).Initializer);

        Assert.Equal((type, "C"), (conversion.Type.Name, conversion.Operand.Type.Name));
    }

    /// <summary>
    /// The reverse needs a cast, also where the object is of the subclass.
    /// </summary>
    [Theory]
    [InlineData("let b: B = a", "SILK2009 6:12: Cannot convert type 'A' to 'B'")]
    [InlineData("let b: B = i", "SILK2009 6:12: Cannot convert type 'I' to 'B'")]
    [InlineData("var b = B(); b = a", "SILK2009 6:18: Cannot convert type 'A' to 'B'")]
    [InlineData("h.P = a", "SILK2009 6:7: Cannot convert type 'A' to 'B'")]
    [InlineData("if i is B { return a }", "SILK2009 6:20: Cannot convert type 'A' to 'B'")]
    [InlineData("Take(a)", "SILK2007 6:6: Argument for parameter 'b' of 'Take': cannot convert type 'A' to 'B'")]
    [InlineData("Take(b: i)", "SILK2007 6:9: Argument for parameter 'b' of 'Take': cannot convert type 'I' to 'B'")]
    [InlineData("Holder(a)", "SILK2007 6:8: Argument for parameter 'P' of 'Holder': cannot convert type 'A' to 'B'")]
    public void ObjectOfABaseType_DoesNotConvertToASubclass(string statement, string error)
        => AssertErrors(
            $"interface I; open class A : I\nclass B : A()\nclass Holder(var P: B)\nfunc Take(b: B) {{ }}\nfunc F(a: A, i: I, h: Holder): B {{\n{statement}\nreturn B() }}\nfunc Main() {{ }}",
            error);

    /// <summary>
    /// A cycle is reported once in each type that is part of it, and a class that only leads to one is not.
    /// </summary>
    [Theory]
    [InlineData("class A : A()", "1:11 A")]
    [InlineData("class A : B()\nclass B : A()", "1:11 A", "2:11 B")]
    [InlineData("open class A : B()\nclass B : A()", "1:16 A", "2:11 B")]
    [InlineData("class A : A.In() { class In }", "1:11 A")]
    [InlineData("open class A : A()", "1:16 A")]
    [InlineData("open class A : B()\nopen class B : A()", "1:16 A", "2:16 B")]
    [InlineData("open class A : B()\nopen class B : C()\nopen class C : A()", "1:16 A", "2:16 B", "3:16 C")]
    [InlineData("class X : A()\nopen class A : B()\nopen class B : A()", "2:16 A", "3:16 B")]
    [InlineData("class A : A.In() { open class In }", "1:11 A")]
    [InlineData("open class A : B.In()\nclass B : A() { open class In }", "1:16 A", "2:11 B")]
    [InlineData("class A : B.X() { open class Y }\nclass B : A.Y() { open class X }", "1:11 A", "2:11 B")]
    [InlineData("open class A : B()\nopen class B : A(), B.Nope", "1:16 A", "2:21 B")]
    [InlineData("open class B : A(), B.Nope\nopen class A : B()", "1:21 B", "2:16 A")]
    public void CycleOfBaseClasses_IsReportedAtEachTypeInIt(string types, params string[] errors)
        => AssertErrors(
            $"{types}\nfunc Main() {{ A().Missing }}",
            [.. errors.Select(static error => error.Split(' ')).Select(static error => $"SILK2189 {error[0]}: The base types of '{error[1]}' lead back to '{error[1]}'")]);

    /// <summary>
    /// A header needs itself also if it lists a base class that is found.
    /// </summary>
    [Theory]
    [InlineData("open class B : A(), B.Nope { }", "1:21")]
    [InlineData("open class B : B.Nope, A() { }", "1:16")]
    [InlineData("open class B : A(), C.Nope\nopen class C : B()", "1:21")]
    [InlineData("open class B : A(), B.Nope, B.Other", "1:21")]
    public void TypeThatAClassWouldInheritFromItself_IsReported(string types, string position)
        => AssertErrors(
            $"{types}\nopen class A {{ }}\nfunc Use(b: B.Nope) {{ b.Missing; B().Missing }}\nfunc Main() {{ }}",
            $"SILK2189 {position}: The base types of 'B' lead back to 'B'");

    /// <summary>
    /// What a header on the cycle says beside it does not explain why the type is not known.
    /// </summary>
    [Theory]
    [InlineData("System.Runtime.Serialization.IFormatterConverter")]
    [InlineData("I, I", "SILK2220 2:24: Interface 'I' is listed more than once")]
    public void CycleBesideAnotherMessage_IsReported(string interfaces, params string[] errors)
        => AssertErrorsBesideWarnings(
            $"open class A : B.X()\nopen class B : A(), {interfaces}\ninterface I\nfunc Main() {{ }}",
            ["SILK2189 1:16: The base types of 'A' lead back to 'A'", .. errors]);

    /// <summary>
    /// A cycle of types that are found by their names is a fact, whatever else the headers list.
    /// </summary>
    [Theory]
    [InlineData("open class A : B(), Missing\nopen class B : A()", "1:16", "2:16", "1:21")]
    [InlineData("open class B : A()\nopen class A : B(), Missing", "2:16", "1:16", "2:21")]
    public void CycleBesideAnUnknownType_IsReported(string types, string a, string b, string missing)
        => AssertErrors(
            $"{types}\nfunc Main() {{ }}",
            $"SILK2189 {a}: The base types of 'A' lead back to 'A'",
            $"SILK2189 {b}: The base types of 'B' lead back to 'B'",
            $"SILK2014 {missing}: The type 'Missing' could not be found");

    /// <summary>
    /// A name that may come from an unknown type is no cycle, also if it is looked up in a type that is being resolved.
    /// </summary>
    [Theory]
    [InlineData("open class A : B(), Missing { }\nopen class B : A.X() { }", "SILK2014 1:21: The type 'Missing' could not be found")]
    [InlineData("open class B : A.X() { }\nopen class A : B(), Missing { }", "SILK2014 2:21: The type 'Missing' could not be found")]
    [InlineData("open class A : B.X()\nopen class B : A(), Bad.Y\nopen class Bad : Missing", "SILK2014 3:18: The type 'Missing' could not be found")]
    [InlineData("open class Bad : Missing\nopen class A : B.X()\nopen class B : A(), Bad.Y", "SILK2014 1:18: The type 'Missing' could not be found")]
    [InlineData(
        "class Fin\nopen class A : B.X()\nopen class B : A(), C.Y\nopen class C : Fin()",
        "SILK2186 4:16: Class 'Fin' is final and cannot be extended; declare it 'open' to allow subclasses")]
    [InlineData("import C.Z\nopen class A : B.X()\nopen class B : A(), Z\nopen class C : Missing", "SILK2014 4:16: The type 'Missing' could not be found")]
    [InlineData(
        "open class O : O.N.Q() {\n    open class N : T.X() { }\n}\nopen class T : Missing",
        "SILK2014 4:16: The type 'Missing' could not be found")]
    [InlineData(
        "open class T : Missing\nopen class O : O.N.Q() {\n    open class N : T.X() { }\n}",
        "SILK2014 1:16: The type 'Missing' could not be found")]
    [InlineData("open class O : Missing { open class N : A.X() { } }\nopen class A : O.N()", "SILK2014 1:16: The type 'Missing' could not be found")]
    [InlineData("open class A : O.N()\nopen class O : Missing { open class N : A.X() { } }", "SILK2014 2:16: The type 'Missing' could not be found")]
    public void NameThatMayComeFromAnUnknownType_IsNoCycle(string types, string error)
        => AssertErrors($"{types}\nfunc Main() {{ }}", error);

    /// <summary>
    /// The name could come from the unknown type only through a header that is being resolved for it, which is a cycle too.
    /// </summary>
    [Theory]
    [InlineData("open class A : B.X(), Missing\nopen class B : A()", "SILK2189 1:16: The base types of 'A' lead back to 'A'", "SILK2014 1:23: The type 'Missing' could not be found")]
    [InlineData("open class B : A()\nopen class A : B.X(), Missing", "SILK2189 2:16: The base types of 'A' lead back to 'A'", "SILK2014 2:23: The type 'Missing' could not be found")]
    public void UnknownTypeInAHeaderThatIsBeingResolved_DoesNotHideTheCycle(string types, params string[] errors)
        => AssertErrors($"{types}\nfunc Main() {{ }}", errors);

    /// <summary>
    /// What is wrong with an interface of a class says nothing about its base class.
    /// </summary>
    [Theory]
    [InlineData("interface I : Missing", "SILK2014 3:15: The type 'Missing' could not be found")]
    [InlineData("interface I : I", "SILK2189 3:15: The base types of 'I' lead back to 'I'")]
    public void LessVisibleBaseClass_IsReportedBesideABrokenInterface(string @interface, string error)
        => AssertErrors(
            $"internal open class B\npublic class A : B(), I\n{@interface}\nfunc Main() {{ }}",
            "SILK2187 2:18: Cannot extend 'B' because it is less visible than 'A'",
            error);

    /// <summary>
    /// The base class of the type around it has another type of the name, which its own header cannot mean yet.
    /// </summary>
    [Fact]
    public void NullableType_IsReportedAsTheTypeThatWasFound()
        => AssertErrors(
            "import System.Text.StringBuilder as X\nopen class O : B(), O.M.Q {\nopen class M : X?\n}\nopen class B { open class X }\nfunc Main() { }",
            "SILK2187 3:16: Cannot extend 'StringBuilder?' because no type can extend or implement a nullable type");

    /// <summary>
    /// A type that is the only one in the header of the type around it could be inherited only from itself, so it does not exist.
    /// </summary>
    [Theory]
    [InlineData("class A : A.Itm { interface Item }", "1:11", "A.Itm")]
    [InlineData("open class A : A.Itm() { open class Item }", "1:16", "A.Itm")]
    [InlineData("interface A : A.Itm", "1:15", "A.Itm")]
    [InlineData("class Outer { class A : Outer.A.Itm { interface Item } }", "1:25", "Outer.A.Itm")]
    [InlineData("class A : A.Itm.Deep { interface Item }", "1:11", "A.Itm.Deep")]
    [InlineData("class B : A.Other\nclass A : A.Itm { interface Item }", "2:11", "A.Itm")]
    [InlineData("import A as B\nclass A : B.Itm { interface Item }", "2:11", "B.Itm")]
    public void MissingNestedType_AsTheOnlyTypeInItsOwnHeader_IsNotFound(string types, string position, string name)
        => AssertErrors($"{types}\nfunc Main() {{ }}", $"SILK2014 {position}: The type '{name}' could not be found");

    [Fact]
    public void NestedType_AsTheOnlyTypeInItsOwnHeader_IsFound()
        => AssertNoDiagnostics("class A : A.Item { interface Item { func F(): Int = 1 } }\nfunc Main() { let item: A.Item = A(); item.F() }");

    /// <summary>
    /// The class that cannot be listed may be the one that has the types which the body names.
    /// </summary>
    [Theory]
    [InlineData("class C : A(), B() { func Use(i: Item) { } }")]
    [InlineData("open class C : A(), B()\nclass D : C() { func Use(i: Item) { } }")]
    [InlineData("class C : A(), B() { class In { func Use() { Item() } } }")]
    public void TypeOfASecondBaseClass_IsNotReported(string types)
        => AssertErrors(
            $"{types}\nopen class A\nopen class B {{ open class Item }}\nfunc Main() {{ }}",
            $"SILK2188 1:{types.IndexOf("B()", StringComparison.Ordinal) + 1}: Class 'C' can have only one base class; it already extends 'A'");

    [Fact]
    public void FinalClassOutsideTheCycle_IsReportedAsFinal()
        => AssertErrors(
            "class A : B()\nclass B : B()\nfunc Main() { }",
            "SILK2186 1:11: Class 'B' is final and cannot be extended; declare it 'open' to allow subclasses",
            "SILK2189 2:11: The base types of 'B' lead back to 'B'");

    [Fact]
    public void NestedClass_CanExtendTheOneAroundIt()
        => AssertNoDiagnostics(
            "open class A(let N: Int) { class In : A(1) { func F(): Int = N }\nopen class In2\nclass In3 : In2() }\nfunc Main() { A.In().F(); let a: A = A.In() }");

    /// <summary>
    /// The header is outside the body of the class, so a type that it inherits is not in scope there.
    /// </summary>
    [Fact]
    public void TypeInTheHeader_IsNotLookedUpInTheClass()
        => AssertErrors(
            "open class A { open class In }\nclass B(let P: In) : A() { let Q: In = In() }\nfunc Main() { }",
            "SILK2014 2:16: The type 'In' could not be found");

    [Fact]
    public void InheritedNestedType_ComesBeforeThoseOfTheClassesAroundIt()
        => AssertErrors(
            """
            open class Base { class T(let Inherited: Int) }
            class Outer {
                class T(let Around: Int)
                class Inner : Base() { func F() { T(1).Inherited; T(1).Around } }
                class Other { func F() { T(1).Inherited; T(1).Around } }
            }
            class T(let Top: Int)
            func Main() { }
            """,
            "SILK2065 4:60: The type 'T' has no member named 'Around'",
            "SILK2065 5:35: The type 'T' has no member named 'Inherited'");

    /// <summary>
    /// An import can name what a class inherits, although the header of the class needs the imports.
    /// </summary>
    [Fact]
    public void ImportOfAnInheritedMember_IsCheckedLikeAnOwnOne()
        => AssertErrors(
            """
            namespace N
            import N.D.Missing
            import N.D.Method
            import N.D.Hidden
            import N.D.Node as Renamed
            import System.IO.StringWriter as Writer
            class D : B()
            open class B : Writer() {
                func Method() { }
                private class Hidden
                open class Node
            }
            class E : Renamed()
            func Main() { let n: B.Node = E() }
            """,
            "SILK2079 2:12: Cannot import 'N.D.Missing': 'N.D.Missing' does not exist",
            "SILK2080 3:12: Cannot import 'N.D.Method': it is a member of the type 'D', and only types and namespaces can be imported",
            "SILK2066 4:12: 'Hidden' is private and cannot be used here");

    /// <summary>
    /// A <c>private</c> member of a base class is reported as such also where its name stands alone.
    /// </summary>
    [Theory]
    [InlineData("Secret()")]
    [InlineData("let a = Secret")]
    [InlineData("Secret = 1")]
    [InlineData("Value = 1", "Value")]
    [InlineData("let a = Value", "Value")]
    public void PrivateMemberOfABaseClass_CannotBeUsedByItsName(string use, string name = "Secret")
        => AssertErrors(
            $"open class A {{ private func Secret(): Int = 1; private var Value: Int = 1 }}\nclass B : A() {{ func F() {{\n{use} }} }}\nfunc Main() {{ }}",
            $"SILK2066 3:{use.IndexOf(name, StringComparison.Ordinal) + 1}: '{name}' is private and cannot be used here");

    /// <summary>
    /// What a class with a reported base type inherits is not known, so nothing that may come from it is reported,
    /// also in the classes that extend it.
    /// </summary>
    [Fact]
    public void ClassThatExtendsOneWithAnUnknownBaseType_ReportsNothingThatMayBeInherited()
        => AssertErrors(
            """
            open class A : Missing() { func Own(n: Int) { } }
            class B : A() { func F(n: Node) { Nope(); Own(""); self.Own(1, 2); self.Q; Unknown = 1 } }
            func Main() { B()[1]; B() + 1; let i: IDisposable = B(); let a: A = B(); let s: String = B() }
            """,
            "SILK2014 1:16: The type 'Missing' could not be found",
            "SILK2009 3:90: Cannot convert type 'B' to 'String'");

    /// <summary>
    /// The base class is known, so what fits nothing in the class and its base classes is an error.
    /// </summary>
    [Theory]
    [InlineData("C().Own(Print(1))", "SILK2016 5:23: An expression of type 'Unit' does not produce a value")]
    [InlineData("C().Own(n: 1, n: 2)", "SILK2048 5:29: Parameter 'n' of 'C.Own' is given more than one argument")]
    [InlineData("C().Two(\"a\", \"b\")", "SILK2056 5:19: The call to 'C.Two' is ambiguous between 2 overloads\n3:6: Candidate: C.Two(a: Any, b: String)\n3:39: Candidate: C.Two(a: String, b: Any)")]
    [InlineData("C().Own(\"\")", "SILK2007 5:23: Argument for parameter 'n' of 'C.Own': cannot convert type 'String' to 'Int'")]
    [InlineData("C().Based(\"\")", "SILK2007 5:25: Argument for parameter 'n' of 'Base.Based': cannot convert type 'String' to 'Int'")]
    [InlineData("C().Missing", "SILK2065 5:19: The type 'C' has no member named 'Missing'")]
    [InlineData("C().Missing()", "SILK2065 5:19: The type 'C' has no member named 'Missing'")]
    [InlineData("C.Own(1)", "SILK2067 5:17: 'C.Own' is not static; use it through a value of type 'C'")]
    [InlineData("C.Based(1)", "SILK2067 5:17: 'C.Based' is not static; use it through a value of type 'C'")]
    [InlineData("C() + C()", "SILK2020 5:19: Operator '+' cannot be applied to operands of type 'C' and 'C'")]
    [InlineData("C()[0]", "SILK2090 5:18: A value of type 'C' cannot be indexed")]
    [InlineData("C() === Other()", "SILK2020 5:19: Operator '===' cannot be applied to operands of type 'C' and 'Other'")]
    [InlineData("let o: Other = C()", "SILK2009 5:30: Cannot convert type 'C' to 'Other'")]
    [InlineData("let i: IDisposable = C()", "SILK2009 5:36: Cannot convert type 'C' to 'IDisposable'")]
    public void WhatFitsNothing_InAClassWithABaseClass_IsReported(string statement, string error)
        => AssertErrors(
            $$"""
            open class Base { func Based(n: Int) { } }
            class C : Base() { func Own(n: Int) { }
            func Two(a: Any, b: String) { }; func Two(a: String, b: Any) { } }
            class Other
            func Main() { {{statement}} }
            """,
            error);

    [Fact]
    public void AssignmentBeforeTheBaseConstructor_IsNotOneOfAnInheritedLet()
        => AssertErrors(
            "open class A(let N: Int)\nclass B() : A(1) { init { N = 2 }\ninit(n: Int) : self() { self.N = n } }\nfunc Main() { }",
            "SILK2022 2:27: Cannot assign to 'N' because it is declared with 'let'; declare it with 'var' to allow changes",
            "SILK2022 3:30: Cannot assign to 'N' because it is declared with 'let'; declare it with 'var' to allow changes");

    /// <summary>
    /// The arguments of the base constructor see the parameters of the class, the top level and nothing of the object.
    /// </summary>
    [Fact]
    public void ArgumentsOfTheBaseConstructor_UseTheParametersAndTheTopLevel()
        => AssertNoDiagnostics(
            "open class A(let N: Int, let M: Int = 1)\nlet Top = 4\nfunc F(n: Int): Int = n\nclass B(n: Int, let P: Int) : A(F(n) + P, Top)\nclass C(N: Int) : A(N)\nfunc Main() { }");

    [Fact]
    public void ConstructorOfTheBaseClass_IsNotInherited()
        => AssertErrors(
            "open class A { init(n: Int) { } }\nclass B : A { init() : super(1) { } }\nfunc Main() { B(1) }",
            "SILK2006 3:17: Too many arguments for 'B': it takes 0");

    /// <summary>
    /// Every type that a class can use is known before any class is checked, so the order of the declarations is free.
    /// </summary>
    [Fact]
    public void InferredTypesAcrossClasses_AreFound()
        => AssertNoDiagnostics(
            "class C : B() { func F() = G() + Value }\nopen class B : A() { func G() = Value }\nopen class A { let Value = Top }\nlet Top = 3\nfunc Main() { let n: Int = C().F() }");
}
