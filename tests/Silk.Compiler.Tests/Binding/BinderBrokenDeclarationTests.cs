using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The checks that compare the members of a type with those that it inherits. They work by name. A member with an error in its
/// declaration stops them for its name, in its type and the subtypes, and a header with an error stops them for every name.
/// </summary>
public sealed class BinderBrokenDeclarationTests
{
    private const string Main = "\nfunc Main() { }";

    // ---- A broken member ----

    [Theory]
    [InlineData("interface I { func Work(n: Int): Int }\nclass K : I { override func I.Work(n: Nope): Int = 1; func Work(n: Int): Int = 2 }", "2:39")]
    [InlineData("interface M { func F(n: Int): Int }\ninterface P { let F: Int }\nclass A : M, P { override func M.F(n: Nope): Int = 1; override let F: Int = 3 }", "3:39")]
    [InlineData("interface I { func F(n: Int); func F(s: String) }\nclass K : I { override func F(n: Int) { }; func F(s: String) { }; func F(c: Nope) { } }", "2:77")]
    [InlineData("interface I { func F(n: Int) }\nstruct K : I { func F(n: Int) { }; func F(c: Nope) { } }", "2:46")]
    [InlineData("interface I { func F(n: Int) }\ninterface K : I { func F(n: Int) { }; func F(c: Nope) { } }", "2:49")]
    [InlineData("open class X { open let P: Int = 1 }\nclass K : X() { let P: Nope = 1 }", "2:24")]
    [InlineData("open class X { func F(n: Int) { } }\nopen class Y : X() { func F(n: Nope) { } }\nclass K : Y() { func F(n: Int) { }; let G = 1 }", "2:32")]
    public void MemberBesideABrokenOneOfItsName_IsNotCompared(string types, string position)
        => AssertErrors($"{types}{Main}", $"SILK2014 {position}: The type 'Nope' could not be found");

    [Theory]
    [InlineData("interface A { func F(): Int }\ninterface B { func F(): String }\ninterface M : A, B { override func B.F(): String = \"x\" }\ninterface O : M { override func F(): Nope = 9 }\nclass C : O", "4:38")]
    [InlineData("interface A { func F(): String }\ninterface B { func F(): String }\ninterface J : A, B { override func F(): String }\ninterface Default : A { override func F() = \"Default\" }\nopen class K : B { open func F(): Nope = 5; override func B.F() = \"K\" }\nabstract class K2 : K(), Default\nclass H : K2(), J", "5:35")]
    [InlineData("interface A { func G(): Int }\nopen class C : A { override func A.G(): Int = 2; open func G(): Nope = \"\" }\nclass D : C(), A { override func G() = \"D.G\" }", "2:65")]
    [InlineData("class Outer {\n    private interface Hidden : First { override func Make(c: Nope): Int = 1 }\n    open class Shown : Hidden\n}\ninterface First { func Make(a: Int = 3): Int }\nclass Sub : Outer.Shown() { func Calls(): Int = super.Make(4) + super.Make() }", "2:62")]
    [InlineData("interface I { func F(n: Int): Int }\nopen class X { private func F(n: Nope): Int = 1 }\nclass C : X(), I", "2:34")]
    [InlineData("interface A { func F(n: Int): String }\ninterface B { func F(n: Int): Int }\ninterface J { func F(n: Nope) }\nclass C : J, A, B { override func F(n: Int) = 1 }", "3:25")]
    [InlineData("interface A { func F(n: Int = 1) }\ninterface B { func F(n: Int = 2) }\ninterface J : A { override func F(n: Nope) { } }\nclass C : J, B { override func F(n: Int) { } }", "3:38")]
    [InlineData("abstract class A { abstract let P: Nope }\nclass C : A() { override let P: Int; init { P = 1 } }", "1:36")]
    [InlineData("public abstract class A { internal open let P: Nope = 1 }\npublic abstract class B : A() { override let P = Hidden() }\nclass Hidden", "1:48")]
    public void MemberBelowABrokenOneOfItsName_IsNotCompared(string types, string position)
        => AssertErrors($"{types}{Main}", $"SILK2014 {position}: The type 'Nope' could not be found");

    /// <summary>
    /// The result of a use has an unknown type, whichever of the members the use would mean.
    /// </summary>
    [Theory]
    [InlineData("interface A { func Make(): Any }\ninterface B { func Make(): Nope }\ninterface AB : A, B", "func T(x: AB) { x.Make().Length }", "2:28")]
    [InlineData("interface A { func Make(): Any }\ninterface B { func Make(): Nope }\ninterface AB : B, A", "func T(x: AB) { x.Make().Length }", "2:28")]
    [InlineData("interface A { let Make: Any }\ninterface B { let Make: Nope }\ninterface AB : A, B { func U() { Make.Length } }", "func T(x: AB) { x.Make.Length }", "2:25")]
    [InlineData("open class A { let P: Nope = 1 }\nclass AB : A() { let P: Int = 1; func U() { P.Length; self.P.Length } }", "func T(x: AB) { x.P.Length; x.P(1) }", "1:23")]
    [InlineData("open class A { func F(n: Nope): Int = 1 }\nclass AB : A() { let F: Int = 1; func U() { F.Length; F(1); super.F(2).Length } }", "func T(x: AB) { x.F.Length; x.F(true).Length }", "1:26")]
    public void UseOfABrokenMember_HasAnUnknownType(string types, string use, string position)
        => AssertErrors($"{types}\n{use}{Main}", $"SILK2014 {position}: The type 'Nope' could not be found");

    /// <summary>
    /// Whether an override fits an inferred type is known only later, but still before the subclasses are checked and the uses.
    /// </summary>
    [Theory]
    [InlineData("interface I { func F(): String }\nopen class A { open func F() = 1 }\nopen class B : A(), I { override func F() = 2 }\nclass C : B() { override func F(): String = \"\" }", "func T(b: B, c: C): Int = c.F().Length + b.F().Length", "3:39")]
    [InlineData("interface I { func F(): String }\nopen class A { open func F() = 1 }\nabstract class B : A(), I { override func F(): Int = 2 }\nclass C : B() { override func F() = \"\" }", "func T(b: B): Int = b.F().Length", "3:48")]
    [InlineData("interface I { let F: String }\nopen class A { open let F = 1 }\nopen class B : A(), I { override let F = 2 }\nclass C : B() { override let F = 3 }", "func T(b: B, c: C): String = c.F + b.F.Length", "3:38")]
    [InlineData("interface I { let F: String }\nopen class A { open let F = 1 }\nclass B : A(), I { override let F: Int = 2; func G(): String = F }", "func T(b: B): String = b.F", "3:36")]
    [InlineData("interface I { func F() = \"\" }\n\nopen class B : I { override func F(): Int = 2 }\nclass C : B() { override func F(): String = \"\" }", "func T(b: B): String = b.F()", "3:39")]
    [InlineData("interface I { func F() = \"\" }\n\ninterface J : I { override func F() = 2 }\nclass C : J { override func F() = \"\" }", "func T(j: J): String = j.F()", "3:33")]
    [InlineData("interface I { func F(n: Int = 1) = \"\" }\n\ninterface J : I { override func F(n: Int): Int = 1 }\ninterface K { func F(n: Int): Int }", "class C : J, K { override func F(n: Int) = \"\"; override func K.F(n: Int) = 1 }", "3:44")]
    [InlineData("interface I { func F() = \"\"; func G() = \"\" }\ninterface H : I { override func G() = Use() }\ninterface J : I { override func F(): Int = 1 }\nclass C : J { override func F() = \"\" }", "func Use() = Str((C() as I).F(), C().F())\nfunc Str(a: Any, b: Any): String = \"\"", "3:38")]
    public void MemberThatDoesNotFitAnInferredOne_IsReportedAlone(string types, string use, string position)
        => AssertErrors(
            $"{types}\n{use}{Main}",
            $"SILK2126 {position}: 'F' returns 'Int', but 'I.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n1:{types.IndexOf('F', StringComparison.Ordinal) + 1}: 'I.F' is declared here");

    [Theory]
    [InlineData("interface M { func F(n: Int): Int }\nclass E : M { override func M.F(n: Int) }", "SILK2104 2:31: 'M.F' must have a body")]
    [InlineData("interface M { func F(n: Int): Int }\nclass E : M { override func F(n: Int) }", "SILK2195 2:29: Method 'F' must have a body or be marked 'abstract'")]
    [InlineData("interface M { func F(n: Int): Int }\nstruct E : M { override func F(n: Int) }", "SILK2104 2:30: 'F' must have a body")]
    public void MemberWithoutABody_IsReportedOnce(string types, string error) => AssertErrors($"{types}{Main}", error);

    /// <summary>
    /// A mistake in a member stops the checks only for its name, and only in its type and the subtypes.
    /// </summary>
    [Theory]
    [InlineData("func G(n: Nope) { }", "SILK2014 2:72: The type 'Nope' could not be found")]
    [InlineData("func G()", "SILK2195 2:67: Method 'G' must have a body or be marked 'abstract'")]
    [InlineData("override func I.G(n: Nope) { }", "SILK2014 2:83: The type 'Nope' could not be found")]
    [InlineData("let G: Nope = 1", "SILK2014 2:69: The type 'Nope' could not be found")]
    public void MistakeInAMemberOfAnotherName_SilencesNothing(string broken, string error)
        => AssertErrors(
            $"interface I {{ func F(); let P: Int; func H(); func G() }}\nclass K : I {{ func F() {{ }}; let P: Int = 1; let Q: Int = \"\"; {broken} }}{Main}",
            "SILK2223 2:20: 'F' must be marked 'override' because it implements 'I.F'\n1:20: 'I.F' is declared here",
            "SILK2223 2:33: 'P' must be marked 'override' because it implements 'I.P'\n1:29: 'I.P' is declared here",
            "SILK2198 2:7: 'K' does not implement 'I.H()'",
            "SILK2009 2:58: Cannot convert type 'String' to 'Int'",
            error);

    [Fact]
    public void MistakeInASubtypeOrAnUnrelatedType_SilencesNothing()
        => AssertErrors(
            $$"""
            interface I { func F(): Int }
            open class K : I { func F() = 1 }
            class Sub : K() { func F(n: Nope) { } }
            class Other : I { func F(n: Nope) { } }
            interface A { let F: Int }
            func T(k: K) { k.F().Length }{{Main}}
            """,
            "SILK2223 2:25: 'F' must be marked 'override' because it implements 'I.F'\n1:20: 'I.F' is declared here",
            "SILK2014 3:29: The type 'Nope' could not be found",
            "SILK2014 4:29: The type 'Nope' could not be found");

    // ---- A broken header ----

    [Theory]
    [InlineData("interface P { let O: Any; func F(): Any }\nclass S : Nope(), P { override var O: String = \"\"; override func F(): Int = 1 }", "2:11")]
    [InlineData("class C : Nope(), System.IComparable", "1:11")]
    [InlineData("interface P { func F(): Any; func G() }\nstruct S : Nope, P { func F(): Int = 1 }", "2:12")]
    [InlineData("interface P { func F(): Any }\ninterface S : Nope, P { func F(): Int = 1; let P: Int }", "2:15")]
    [InlineData("interface P { func F(): Any }\nopen class S : Nope, P\nclass T : S() { func F() { }; let G: Int = 1; override func P.F() { } }", "2:16")]
    [InlineData("interface A { func F(): Int }\ninterface B { func F(): String }\nclass T : A, B, Nope", "3:17")]
    [InlineData("abstract class A { abstract func F(): Int }\nclass T : A(), Nope { func U(): Int = super.F() }", "2:16")]
    [InlineData("struct S : Nope { override func ToString(): Int = 1; func T() { Print(\"${self} ${ToString()}\"); let n: Int = ToString() } }", "1:12")]
    [InlineData("class S : Nope { override func ToString(): Int = 1; func T() { Print(\"${self} ${ToString()}\") } }", "1:11")]
    public void MembersOfATypeWithABrokenHeader_AreNotCompared(string types, string position)
        => AssertErrors($"{types}{Main}", $"SILK2014 {position}: The type 'Nope' could not be found");

    /// <summary>
    /// A member that would hide or not fit an inherited one is not reported, and neither are its uses.
    /// </summary>
    [Theory]
    [InlineData("open class A { let P: String = \"\" }\nclass C : A(), Nope { class P }", "let s: String = c.P", "2:16")]
    [InlineData("open class A { let P: String = \"\" }\nclass C : A(), Nope { let P: Int = 1 }", "let s: String = c.P", "2:16")]
    [InlineData("interface A { func P(n: Int): Int = 1 }\nclass C : A, Nope { class P { } }", "c.P()", "2:14")]
    [InlineData("interface A { func P(): Int }\ninterface C : A, Nope { override func P(): String = \"\" }", "let n: Int = c.P()", "2:18")]
    [InlineData("interface A { let P: Int }\nclass C : A, Nope { override let P: String = \"\" }", "let n: Int = c.P", "2:14")]
    [InlineData("open class A { open func P() = 1 }\nclass C : A(), Nope { override func P(): String = \"\" }", "let n: Int = c.P()", "2:16")]
    public void UseOfAMemberThatDoesNotFit_BelowABrokenHeader_IsNotReported(string types, string use, string position)
        => AssertErrors($"{types}\nfunc T(c: C) {{ {use} }}{Main}", $"SILK2014 {position}: The type 'Nope' could not be found");

    /// <summary>
    /// The type that is missing may extend the one around a protected nested type, or have another one of its name. That is so
    /// wherever the type is written, as in a call of its constructor.
    /// </summary>
    [Theory]
    [InlineData("func T(o: Any): Bool = o is Animal.Engine")]
    [InlineData("func T(o: Any) { o !is Animal.Engine; o as Animal.Engine }")]
    [InlineData("func T(o: Any): Int = when o { is Animal.Engine -> 1; else -> 2 }")]
    [InlineData("private func T(e: Animal.Engine): Animal.Engine { let x: Animal.Engine = e; return x }")]
    [InlineData("private let E: Animal.Engine = Animal.Engine()")]
    [InlineData("private class Inner : Animal.Engine()")]
    [InlineData("private class Inner { func T(o: Any): Bool = o is Animal.Engine }")]
    [InlineData("func T(o: Any): Bool = o is System.ComponentModel.TypeConverter.SimplePropertyDescriptor")]
    public void ProtectedNestedType_BelowABrokenHeader_IsNotReported(string member)
    {
        AssertErrors($"open class Animal {{ protected open class Engine }}\nclass Dog : Nope() {{ {member} }}{Main}", "SILK2014 2:13: The type 'Nope' could not be found");
        AssertErrors(
            $"class Animal {{ protected open class Engine }}\nclass Dog : Animal() {{ {member} }}{Main}",
            "SILK2186 2:13: Class 'Animal' is final and cannot be extended; declare it 'open' to allow subclasses");
        AssertErrors(
            $"open class Animal {{ protected open class Engine }}; open class Cat\nclass Dog : Cat(), Animal() {{ {member} }}{Main}",
            "SILK2188 2:20: Class 'Dog' can have only one base class; it already extends 'Cat'");
    }

    /// <summary>
    /// A class whose header is right inherits nothing that is not known, and neither do a struct and the types beside it.
    /// </summary>
    [Fact]
    public void ProtectedNestedType_IsReportedWhereNoHeaderAroundIsBroken()
        => AssertErrors(
            $$"""
            open class Animal { protected open class Engine }; class Broken : Nope()
            class Dog { func T(o: Any): Bool = o is Animal.Engine }
            class Cat : Animal.Engine()
            struct Cow : Nope { func T(o: Any): Bool = o is Animal.Engine }
            func T(o: Any): Bool = o is Animal.Engine{{Main}}
            """,
            "SILK2014 1:67: The type 'Nope' could not be found",
            "SILK2066 2:48: 'Engine' is protected and cannot be used here",
            "SILK2066 3:20: 'Engine' is protected and cannot be used here",
            "SILK2014 4:14: The type 'Nope' could not be found",
            "SILK2066 4:56: 'Engine' is protected and cannot be used here",
            "SILK2066 5:36: 'Engine' is protected and cannot be used here");

    [Fact]
    public void BrokenHeader_SilencesNothingElsewhere()
        => AssertErrors(
            $"interface I {{ func F(): Int }}\nclass K : I {{ func F() = 1 }}\nclass Sub : Nope, I\nclass E : I\nclass U : Nope {{ override func F(): Int = 1; func G(): String = F() }}{Main}",
            "SILK2223 2:20: 'F' must be marked 'override' because it implements 'I.F'\n1:20: 'I.F' is declared here",
            "SILK2014 3:13: The type 'Nope' could not be found",
            "SILK2198 4:7: 'E' does not implement 'I.F(): Int'",
            "SILK2014 5:11: The type 'Nope' could not be found",
            "SILK2009 5:65: Cannot convert type 'Int' to 'String'");
}
