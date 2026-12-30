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
    [InlineData("open class B { func F(n: Int): Int = 1; func F(n: Nope): Int = 1 }\ninterface I { func F(a: Int, b: Int): Int }", "func T(x: Any) { if x is B && x is I { x.F(1).Length } }", "1:51")]
    [InlineData("class C : System.Attribute() { func IsDefined(n: Nope): Int = 1 }", "func T() { let a: C = .IsDefined(1) }", "1:50")]
    public void UseOfABrokenMember_HasAnUnknownType(string types, string use, string position)
        => AssertErrors($"{types}\n{use}{Main}", $"SILK2014 {position}: The type 'Nope' could not be found");

    /// <summary>
    /// An interface that is not known may declare the member with a closer type than the known one does.
    /// </summary>
    [Theory]
    [InlineData("interface K : I, Nope", "k.P + 1", "2:18")]
    [InlineData("interface K : Nope, I", "k.P + 1", "2:15")]
    [InlineData("interface K : I, Nope", "k.P.Length", "2:18")]
    [InlineData("interface K : I, Nope { func G() { P + 1; self.P + 1 } }", "k.P = 1", "2:18")]
    [InlineData("abstract class K : I, Nope", "k.P + 1", "2:23")]
    [InlineData("interface J : Nope\ninterface K : I, J", "k.P + 1", "2:15")]
    public void PropertyBesideAnUnknownInterface_HasAnUnknownType(string types, string use, string position)
        => AssertErrors($"interface I {{ let P: Any? }}\n{types}\nfunc T(k: K) {{ {use} }}{Main}", $"SILK2014 {position}: The type 'Nope' could not be found");

    /// <summary>
    /// What a class declares hides what it may inherit, also for its subclasses.
    /// </summary>
    [Theory]
    [InlineData("class K : Nope { let P: Any? = null }", "1:11")]
    [InlineData("open class B : Nope { let P: Any? = null }; class K : B()", "1:16")]
    public void PropertyThatHidesAnUnknownOne_IsChecked(string types, string position)
        => AssertErrors(
            $"{types}\nfunc T(k: K): Int = k.P + 1{Main}",
            $"SILK2014 {position}: The type 'Nope' could not be found",
            "SILK2020 2:25: Operator '+' cannot be applied to operands of type 'Any?' and 'Int'");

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
    [InlineData("interface M { func F(n: Int): Int }\nclass E : M { override func F(n: Int) }", "SILK2195 2:29: Method 'F' must have a body")]
    [InlineData("interface M { func F(n: Int): Int }\nstruct E : M { override func F(n: Int) }", "SILK2104 2:30: 'F' must have a body")]
    public void MemberWithoutABody_IsReportedOnce(string types, string error) => AssertErrors($"{types}{Main}", error);

    /// <summary>
    /// A mistake in a member stops the checks only for its name, and only in its type and the subtypes.
    /// </summary>
    [Theory]
    [InlineData("func G(n: Nope) { }", "SILK2014 2:72: The type 'Nope' could not be found")]
    [InlineData("func G()", "SILK2195 2:67: Method 'G' must have a body")]
    [InlineData("override func I.G(n: Nope) { }", "SILK2014 2:83: The type 'Nope' could not be found")]
    [InlineData("let G: Nope = 1", "SILK2014 2:69: The type 'Nope' could not be found")]
    public void MistakeInAMemberOfAnotherName_SilencesNothing(string broken, string error)
        => AssertErrors(
            $"interface I {{ func F(); let P: Int; func H(); func G() }}\nclass K : I {{ func F() {{ }}; let P: Int = 1; let Q: Int = \"\"; {broken} }}{Main}",
            "SILK2122 2:20: 'F' must be marked 'override' because it overrides 'I.F'\n1:20: 'I.F' is declared here",
            "SILK2122 2:33: 'P' must be marked 'override' because it overrides 'I.P'\n1:29: 'I.P' is declared here",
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
            "SILK2122 2:25: 'F' must be marked 'override' because it overrides 'I.F'\n1:20: 'I.F' is declared here",
            "SILK2014 3:29: The type 'Nope' could not be found",
            "SILK2014 4:29: The type 'Nope' could not be found");

    [Fact]
    public void MistakeInAnArgument_IsReportedIfTheMemberFailed()
        => AssertErrors(
            $"class C {{ let P = undefined\nfunc G() {{ self.P(nope) }} }}\nfunc T() {{ C.P(nope) }}{Main}",
            "SILK2001 1:19: The name 'undefined' does not exist in the current context",
            "SILK2001 2:19: The name 'nope' does not exist in the current context",
            "SILK2001 3:16: The name 'nope' does not exist in the current context");

    // ---- A member that a type leaves out, or must choose ----

    /// <summary>
    /// The member that is missing would be the one that runs, whether the type of the use is written or inferred.
    /// </summary>
    [Theory]
    [InlineData("abstract class S { abstract func F(): Int }\nopen class R : S()", "override func F(): Int = super.F() * 2", "S.F(): Int")]
    [InlineData("abstract class S { abstract func F(): Int }\nopen class R : S()", "override func F() = super.F() * 2", "S.F(): Int")]
    [InlineData("abstract class S { abstract func F(): Int }\nopen class R : S()", "override func F(): Int = 1; func G(): String = super<R>.F().Missing", "S.F(): Int")]
    [InlineData("abstract class S { abstract func F(): Int }\nopen class R : S()", "override func F(): Int = 1; func G() = Id(super.F()); func H() = Id(G())", "S.F(): Int")]
    [InlineData("interface S { func F(): Int }\nopen class R : S", "override func F(): Int = super.F() * 2", "S.F(): Int")]
    [InlineData("interface S { func F(): Int }\nopen class R : S", "override func F() = super.F() * 2", "S.F(): Int")]
    [InlineData("abstract class S { abstract let P: Int }\nopen class R : S()", "override let P: Int = 1; func G(): Int = super.P * 2", "S.P: Int")]
    [InlineData("interface S { var P: Int }\nopen class R : S", "override var P: Int = 1; func G() { super.P = super.P + 1; super.P += 1; super.P++ }", "S.P: Int")]
    [InlineData("interface S { let P: Int }\nopen class R : S", "override let P = super.P * 2", "S.P: Int")]
    [InlineData("\nopen class R : System.IDisposable", "override func Dispose() { super.Dispose() }", "IDisposable.Dispose()")]
    public void MemberThatABaseClassLeavesOut_IsNotReportedOnSuper(string types, string member, string missing)
        => AssertErrors(
            $"{types}\nclass C : R() {{ {member} }}\nclass D : R() {{ {member} }}\nfunc Id(n: Int): Int = n{Main}",
            $"SILK2198 2:12: 'R' does not implement '{missing}'");

    /// <summary>
    /// The member that is missing may have other parameter names, and other methods beside it, also where the call is bound
    /// before the class that leaves it out is checked.
    /// </summary>
    [Theory]
    [InlineData("super.F(x: n)")]
    [InlineData("super.F()")]
    [InlineData("super.F(\"a\")")]
    [InlineData("super.F(1, 2).Length")]
    public void ArgumentsOfAMethodThatABaseClassLeavesOut_AreNotCompared(string call)
        => AssertErrors(
            $$"""
            interface I { func F(n: Int): String; func G(): String }
            class C : R() { override func F(n: Int) = {{call}} }
            open class R : I { override func G() = "" }
            class D : R() { override func F(n: Int): String = {{call}}; override func G() = F(1) }{{Main}}
            """,
            "SILK2198 3:12: 'R' does not implement 'I.F(Int): String'");

    /// <summary>
    /// An override in the type above would decide which of the members a use means.
    /// </summary>
    [Theory]
    [InlineData("interface J : A, B", "interface K : J")]
    [InlineData("interface J : A, B", "interface M : J\ninterface K : M")]
    [InlineData("interface J : A, B", "class K : J")]
    [InlineData("interface J : A, B", "struct K : J")]
    [InlineData("open class J : A, B", "class K : J()")]
    public void MemberThatATypeInheritsFromSeveral_IsNotReportedOnSuperBelow(string j, string k)
    {
        var second = j.IndexOf('B', StringComparison.Ordinal) + 1;
        foreach (var type in (string[])[": String", ""])
        {
            AssertErrors(
                $"interface A {{ func F(): String = \"a\" }}\ninterface B {{ func F(): String = \"b\" }}\n{j}\n{k} {{ override func F(){type} = \"k\" + super.F() }}{Main}",
                $"SILK2267 3:{second}: 'J' inherits 'F' from both 'A' and 'B'; override it to choose one\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here");
        }

        AssertErrors(
            $"interface A {{ var P: String get() = \"a\" }}\ninterface B {{ var P: String get() = \"b\" }}\n{j}\n{k} {{ override var P: String get() = \"k\" + super.P }}{Main}",
            $"SILK2267 3:{second}: 'J' inherits 'P' from both 'A' and 'B'; override it to choose one\n1:19: 'A.P' is declared here\n2:19: 'B.P' is declared here");
    }

    /// <summary>
    /// Only what a type above lacks may be meant: not a member of another name, one of another interface that is named, nor one of
    /// the type that the code is in.
    /// </summary>
    [Fact]
    public void MemberThatNoTypeAboveLacks_IsStillReportedOnSuper()
        => AssertErrors(
            $$"""
            interface I { func F(): Int; func G(): Int }; interface A { func H() { } }; interface B { func H() { } }
            open class R : I { override func G(): Int = 1; func U(): Int = super.F() }
            abstract class C : R(), I { func U1() = super<I>.F(); func U2(): String = super.G() }
            interface J : A, B { func U() = super.H() }
            abstract class D : I { func U() = super.F() }{{Main}}
            """,
            "SILK2198 2:12: 'R' does not implement 'I.F(): Int'",
            "SILK2234 2:70: Cannot call 'I.F' with 'super' because it is abstract",
            "SILK2234 3:50: Cannot call 'I.F' with 'super' because it is abstract",
            "SILK2009 3:75: Cannot convert type 'Int' to 'String'\n3:75: use a template to convert it",
            "SILK2267 4:18: 'J' inherits 'H' from both 'A' and 'B'; override it to choose one\n1:66: 'A.H' is declared here\n1:96: 'B.H' is declared here",
            "SILK2269 4:39: 'super.H' could mean 'A.H' or 'B.H'; name one with 'super<A>' or 'super<B>'\n1:66: 'A.H' is declared here\n1:96: 'B.H' is declared here",
            "SILK2234 5:41: Cannot call 'I.F' with 'super' because it is abstract");

    // ---- A broken header ----

    [Theory]
    [InlineData("interface P { let O: Any; func F(): Any }\nclass S : Nope(), P { override var O: String = \"\"; override func F(): Int = 1 }", "2:11")]
    [InlineData("class C : Nope(), System.IComparable", "1:11")]
    [InlineData("interface P { func F(): Any; func G() }\nstruct S : Nope, P { func F(): Int = 1 }", "2:12")]
    [InlineData("interface P { func F(): Any }\ninterface S : Nope, P { func F(): Int = 1; let P: Int }", "2:15")]
    [InlineData("interface P { func F(): Any }\nopen class S : Nope, P\nclass T : S() { func F() { }; let G: Int = 1; override func P.F() { } }", "2:16")]
    [InlineData("interface A { func F(): Int }\ninterface B { func F(): String }\nclass T : A, B, Nope", "3:17")]
    [InlineData("abstract class A { abstract func F(): Int }\nclass T : A(), Nope { func U(): Int = super.F() }", "2:16")]
    [InlineData("open class A : Nope { private var X: Int = 1 }\nclass T : A() { func U() { super.X; super<A>.X; self.X } }", "1:16")]
    [InlineData("interface A : Nope { private var X: Int get() = 1 }\nclass T : A { func U() { super.X; super<A>.X; self.X } }", "1:15")]
    [InlineData("struct S : Nope { override func ToString(): Int = 1; func T() { Print(\"${self} ${ToString()}\"); let n: Int = ToString() } }", "1:12")]
    [InlineData("class S : Nope { override func ToString(): Int = 1; func T() { Print(\"${self} ${ToString()}\") } }", "1:11")]
    [InlineData("class S : Nope { func F(): Int = 1; func T() { self.F<Int>() } }", "1:11")]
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

    [Fact]
    public void ProtectedNestedType_InTheHeaderOfAClassBelowABrokenHeader_IsNotReported()
        => AssertErrors(
            $"open class Animal {{ protected open class Engine }}\nopen class Mid(b: Any) : Nope()\nclass Dog(o: Any, c: Bool = o is Animal.Engine) : Mid(o as Animal.Engine){Main}",
            "SILK2014 2:26: The type 'Nope' could not be found");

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

    /// <summary>
    /// A header that is still being bound because its own class inherits the type that it names is not a broken one.
    /// </summary>
    [Fact]
    public void ProtectedNestedType_InAClassWhoseHeaderNeedsIt_IsReported()
        => AssertErrors(
            $"open class Q {{ interface Deep }}\nopen class Animal {{ protected open class Engine : Q() }}\nclass Outer : Outer.J.Deep {{ open class J : Animal.Engine() }}{Main}",
            "SILK2066 3:52: 'Engine' is protected and cannot be used here");

    [Fact]
    public void BrokenHeader_SilencesNothingElsewhere()
        => AssertErrors(
            $"interface I {{ func F(): Int }}\nclass K : I {{ func F() = 1 }}\nclass Sub : Nope, I\nclass E : I\nclass U : Nope {{ override func F(): Int = 1; func G(): String = F() }}{Main}",
            "SILK2122 2:20: 'F' must be marked 'override' because it overrides 'I.F'\n1:20: 'I.F' is declared here",
            "SILK2014 3:13: The type 'Nope' could not be found",
            "SILK2198 4:7: 'E' does not implement 'I.F(): Int'",
            "SILK2014 5:11: The type 'Nope' could not be found",
            "SILK2009 5:65: Cannot convert type 'Int' to 'String'\n5:65: use a template to convert it");

    // ---- A type nested in an interface ----

    [Theory]
    [InlineData("func T() { let p = Shape.Part(1); let q: Shape.Part = p; Print(p.N) }")]
    [InlineData("func T(o: Any, s: Shape) { o is Shape.Part; o as Shape.Part; s.Part }")]
    [InlineData("class C : Shape { func T(): Int { let p: Part = Part(1); return p.N } }")]
    [InlineData("struct S : Shape { func T(): Int { let p: Part = Part(1); return p.N } }")]
    [InlineData("interface J : Shape { func T(): Int { let p: Part = Part(1); return p.N } }")]
    [InlineData("open class B : Shape\nclass C : B() { func T(): Int { let p: Part = Part(1); return p.N } }")]
    [InlineData("interface J : Shape\nfunc T() { let p: J.Part = J.Part(1) }")]
    [InlineData("class C : Shape\nfunc T() { let p: C.Part = C.Part(1) }")]
    [InlineData("class C : Shape.Part(1)")]
    public void UseOfATypeInAnInterface_IsNotReported(string use)
        => AssertErrors($"interface Shape {{ class Part(let N: Int) }}\n{use}{Main}", "SILK2224 1:25: An interface cannot have a nested type");

    [Fact]
    public void ImportOfATypeInAnInterface_IsNotReported()
        => AssertErrors(
            $"import Shape.Part\ninterface Shape {{ class Part(let N: Int) }}\nfunc T() {{ let p: Part = Part(1) }}{Main}",
            "SILK2224 2:25: An interface cannot have a nested type");

    [Fact]
    public void OtherNamesOfAnInterfaceWithAType_AreStillReported()
        => AssertErrors(
            $"interface Shape {{ class Part }}\nclass C : Shape {{ func T(x: Shape.Nope, y: Nope) {{ Shape.Nope(); Nope() }} }}\nfunc T(p: Part) {{ Part() }}{Main}",
            "SILK2224 1:25: An interface cannot have a nested type",
            "SILK2014 2:29: The type 'Shape.Nope' could not be found",
            "SILK2014 2:44: The type 'Nope' could not be found",
            "SILK2065 2:58: The type 'Shape' has no member named 'Nope'",
            "SILK2002 2:66: The function 'Nope' does not exist",
            "SILK2014 3:11: The type 'Part' could not be found",
            "SILK2002 3:19: The function 'Part' does not exist");

    // ---- A struct that lists a class ----

    [Theory]
    [InlineData("func T() { let t: Dog.Tag = Dog.Tag(1); Print(t.N); Dog.F(); Print(Dog.P) }", "")]
    [InlineData("func T(o: Any) { o is Dog.Tag; o as Dog.Tag }", "")]
    [InlineData("", " { func T(): Int { let t: Tag = Tag(1); return t.N + F() + P } }")]
    [InlineData("interface Source { func Get(): Animal; let Q: Animal }\nclass D : Source { override func Get(): Dog = Dog(); override let Q: Dog = Dog() }", "")]
    [InlineData("interface Source { func Get(): Animal }\nclass D : Source { override func Get() = Dog() }", "")]
    [InlineData("open class Source { open func Get(): Animal = Animal() }\nclass D : Source() { override func Get(): Dog = Dog() }", "")]
    [InlineData("open class Source { open func Get(): Animal? = null }\nclass D : Source() { override func Get(): Dog? = null }", "")]
    [InlineData("interface Source { func Get(): Animal?; let Q: Animal? }\nclass D : Source { override func Get(): Dog? = null; override let Q: Dog? = null }", "")]
    [InlineData("interface Source { func Get(): Animal? }\nopen class B { func Get(): Dog? = null }\nclass D : B(), Source", "")]
    [InlineData("interface Source { func Get(): Animal? }\ninterface D : Source { override func Get(): Dog? }", "")]
    public void UseOfAStructThatListsAClass_IsNotReported(string use, string body)
        => AssertErrors(
            $"open class Animal {{ class Tag(let N: Int) }}\nstruct Dog : Animal{body}\n{use}{Main}",
            "SILK2221 2:14: 'Dog' can list only interfaces, and 'Animal' is not an interface");

    /// <summary>
    /// Another class is no supertype of the struct, and an interface gives a struct no static members, also one that is not known.
    /// </summary>
    [Fact]
    public void UseThatTheListedClassDoesNotExplain_IsStillReported()
        => AssertErrors(
            $$"""
            open class Animal { class Tag }; class Other
            struct Dog : Animal; struct Cat : Nope
            interface Source { func Get(): Other }
            class D : Source { override func Get(): Dog = Dog() }
            func T() { Cat.F(); let t: Cat.Tag = 1 }{{Main}}
            """,
            "SILK2221 2:14: 'Dog' can list only interfaces, and 'Animal' is not an interface",
            "SILK2014 2:35: The type 'Nope' could not be found",
            "SILK2126 4:41: 'Get' returns 'Dog', but 'Source.Get' returns 'Other'; an override returns the same type or a reference type that is a subtype of it\n3:25: 'Source.Get' is declared here",
            "SILK2065 5:16: The type 'Cat' has no member named 'F'",
            "SILK2014 5:28: The type 'Cat.Tag' could not be found");

    // ---- A type with the modifier 'sealed' ----

    /// <summary>
    /// The entries may cover every value, so the <c>when</c> needs no <c>else</c>, and what follows it may never run.
    /// </summary>
    [Theory]
    [InlineData("func T(s: Shape): Double = when s { is Circle -> 3.0 }")]
    [InlineData("func T(s: Shape): Int { when s { is Circle -> return 1 } }")]
    [InlineData("func T(s: Shape): Int { let x: Int; when s { is Circle -> x = 1 }; return x }")]
    public void WhenOnASealedType_NeedsNoElse(string use)
    {
        const string Error = "SILK2015 1:1: The modifier 'sealed' is not yet supported by the compiler";
        AssertErrors($"sealed interface Shape\nclass Circle : Shape\n{use}{Main}", Error);
        AssertErrors($"sealed class Shape\nclass Circle : Shape()\n{use}{Main}", Error);
    }
}
