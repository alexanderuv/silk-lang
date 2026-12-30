using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Interface members with a body: who can use them, which one a type inherits, and what it cannot inherit together.
/// </summary>
public sealed class BinderDefaultMemberTests
{
    private const string Main = "\nfunc Main() { }";
    private const string Notes = "\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here";

    // ---- Private members ----

    [Theory]
    [InlineData("class C : I { func G() { F(); self.F(); P } }", "3:26: 'F'", "3:36: 'F'", "3:41: 'P'")]
    [InlineData("class C : I { func G() { super.F(); super<I>.F(); super.P; super<I>.P } }", "3:32: 'F'", "3:46: 'F'", "3:57: 'P'", "3:69: 'P'")]
    [InlineData("interface J : I { func G() = F() + P }", "3:30: 'F'", "3:36: 'P'")]
    [InlineData("func Use(i: I) { i.F(); i.P; i.P = 1 }", "3:20: 'F'", "3:27: 'P'", "3:32: 'P'")]
    [InlineData("class C : I { func F() = 2; let P: Int = 1; func G() = F() + P }")]
    [InlineData("interface J : I { func F(): Int; let P: String }")]
    public void PrivateMember_IsUsedOnlyInTheInterface(string declaration, params string[] uses)
        => AssertErrors(
            $"interface I {{ private func F() = 1; private var P: Int get() = 1 set(v) {{ }}\nfunc Own(other: I) = F() + self.P + other.F() }}\n{declaration}{Main}",
            [.. uses.Select(static use => $"SILK2066 {use} is private and cannot be used here")]);

    [Theory]
    [InlineData("class C : I { override func F() = 2 }", "SILK2066 3:29: 'F' is private and cannot be used here\n1:28: 'I.F' is declared here")]
    [InlineData("class C : I { override var P: Int = 1 }", "SILK2066 3:28: 'P' is private and cannot be used here\n2:13: 'I.P' is declared here")]
    [InlineData("struct S : I { override func F() = 2 }", "SILK2066 3:30: 'F' is private and cannot be used here\n1:28: 'I.F' is declared here")]
    [InlineData("interface J : I { override func F() = 2 }", "SILK2066 3:33: 'F' is private and cannot be used here\n1:28: 'I.F' is declared here")]
    public void OverrideOfAPrivateMember_IsReportedWithANoteAtTheMember(string declaration, string error)
        => AssertErrors($"interface I {{ private func F() = 1\nprivate var P: Int get() = 1 set(v) {{ }} }}\n{declaration}{Main}", error);

    /// <summary>
    /// The interface limits the visibility that the error names, and the note is at its member.
    /// </summary>
    [Theory]
    [InlineData("override func F(n: Int) = 2", "SILK2066 4:33: 'F' is protected and cannot be used here\n2:14: 'I.F' is declared here")]
    [InlineData("override var P: Int = 2", "SILK2066 4:32: 'P' is protected and cannot be used here\n3:13: 'I.P' is declared here")]
    public void OverrideOfAPrivateMemberOfAHiddenInterface_IsReportedWithANoteAtTheMember(string member, string error)
        => AssertErrors(
            $"class O {{ protected interface I {{ private func F(s: String) = 1\nprivate func F(n: Int) = 1\nprivate var P: Int get() = 1 }}; open class Z : I }}\nclass D : O.Z() {{ {member} }}{Main}",
            error);

    /// <summary>
    /// A member is never visible where its type is not, so a class does not show the defaults of a hidden interface.
    /// </summary>
    [Fact]
    public void MemberOfAHiddenInterface_IsHiddenToo()
        => AssertErrors(
            $$"""
            class Outer {
                private interface Hidden { func F() = 1; var P: Int get() = 2; func G(): Int }
                class Shown : Hidden { override func G() = F() + P }
                func Use(shown: Shown) = shown.F() + shown.P
            }
            func Use(shown: Outer.Shown) { shown.G(); shown.F(); shown.P }{{Main}}
            """,
            "SILK2066 6:49: 'F' is private and cannot be used here",
            "SILK2066 6:60: 'P' is private and cannot be used here");

    // ---- What a type inherits together ----

    /// <summary>
    /// A type that inherits a member with a body and another one with the same parameters must override it.
    /// </summary>
    [Theory]
    [InlineData("func F() = 1", "func F() = 2")]
    [InlineData("func F(): Int = 1", "func F(): Int")]
    [InlineData("func F(): Int", "func F(): Int = 1")]
    [InlineData("func F() = 1", "func F(): Int")]
    [InlineData("func F(): Any = 1", "func F(): String = \"\"")]
    [InlineData("func F(n: Int, s: String) { }", "func F(m: Int, t: String) { }")]
    public void TypeWithSeveralDefaults_MustOverrideThem(string first, string second)
    {
        var types = $"interface A {{ {first} }}\ninterface B {{ {second} }}\n";
        AssertErrors($"{types}class C : A, B{Main}", $"SILK2267 3:14: 'C' inherits 'F' from both 'A' and 'B'; override it to choose one{Notes}");
        AssertErrors($"{types}abstract class C : A, B{Main}", first == "func F(): Int" || second == "func F(): Int"
            ? $"SILK2377 3:16: 'C' leaves out 'F', but 'A.F' and 'B.F' don't both have a body; declare it 'abstract override' or implement it{Notes}"
            : $"SILK2267 3:23: 'C' inherits 'F' from both 'A' and 'B'; override it to choose one{Notes}");
        AssertErrors($"{types}interface C : A, B{Main}", $"SILK2267 3:18: 'C' inherits 'F' from both 'A' and 'B'; override it to choose one{Notes}");
    }

    [Theory]
    [InlineData("var P: Int get() = 1", "var P: Int get() = 2")]
    [InlineData("var P: Int get() = 1", "let P: Int")]
    [InlineData("var P: Int", "var P: Int get() = 1 set(v) { }")]
    public void TypeWithSeveralDefaultProperties_MustOverrideThem(string first, string second)
        => AssertErrors(
            $"interface A {{ {first} }}\ninterface B {{ {second} }}\nclass C : A, B {{ func G() = P + self.P }}{Main}",
            "SILK2267 3:14: 'C' inherits 'P' from both 'A' and 'B'; override it to choose one\n1:19: 'A.P' is declared here\n2:19: 'B.P' is declared here");

    /// <summary>
    /// The error is at the listed interface that brings in the second member, once for each type that is the first to inherit both.
    /// </summary>
    [Theory]
    [InlineData("class C : A, B, D", "3:14: 'C'")]
    [InlineData("open class C : A, B; class E : C(); class G : C(), A; class H : C() { override func F() = 1 }", "3:19: 'C'")]
    [InlineData("interface C : A, B; interface E : C; class G : E; class H : C, A", "3:18: 'C'")]
    [InlineData("class G : E; interface E : C; interface C : A, B", "3:48: 'C'")]
    [InlineData("open class C : A; class E : C(), B", "3:34: 'E'")]
    [InlineData("interface C : A; interface E : B; class G : C, E", "3:48: 'G'")]
    [InlineData("class C : A, B { func G() { F(); self.F() } }; func Use(c: C) { c.F() }", "3:14: 'C'")]
    [InlineData("class C : A, B { override func F() = 3 }")]
    [InlineData("interface C : A, B { override func F(): Int }")]
    [InlineData("open class E { func F() = 3 }; class C : E(), A, B")]
    [InlineData("open class E : A { override func F() = 3 }; class C : E(), B")]
    public void SeveralDefaults_AreReportedOnce(string declarations, params string[] errors)
        => AssertErrors(
            $"interface A {{ func F() = 1 }}\ninterface B {{ func F() = 2 }}\n{declarations}\ninterface D {{ func F(): Int }}{Main}",
            [.. errors.Select(static error => $"SILK2267 {error} inherits 'F' from both 'A' and 'B'; override it to choose one{Notes}")]);

    /// <summary>
    /// In a diamond, a default wins over the one that it overrides. If both sides override it, the class must choose.
    /// </summary>
    [Theory]
    [InlineData("", "")]
    [InlineData("override func F() = 2", "")]
    [InlineData("", "override func F() = 2")]
    [InlineData("override func F() = 2", "override func F() = 3", "Left", "Right")]
    [InlineData("override func F() = 2", "override func F(): Int", "Left", "Right")]
    [InlineData("override func F(): Int", "override func F() = 2", "Left", "Right")]
    public void Diamond_IsAConflictOnlyIfBothSidesOverride(string left, string right, params string[] conflict)
        => AssertErrors(
            $"interface Top {{ func F() = 1 }}\ninterface Left : Top {{\n{left} }}\ninterface Right : Top {{\n{right} }}\nclass C : Left, Right\nclass D : Top, Left{(left.EndsWith("Int", StringComparison.Ordinal) ? " { override func F() = 1 }" : "")}{Main}",
            conflict is [var first, var second]
                ? [$"SILK2267 6:17: 'C' inherits 'F' from both '{first}' and '{second}'; override it to choose one\n3:15: 'Left.F' is declared here\n5:15: 'Right.F' is declared here"]
                : []);

    /// <summary>
    /// A default that an interface makes abstract again is missing in a class that can be created.
    /// </summary>
    [Theory]
    [InlineData("class C : B", "SILK2198 3:7: 'C' does not implement 'B.F(): Int' and 'B.P: Int'")]
    [InlineData("class C : A, B", "SILK2198 3:7: 'C' does not implement 'B.F(): Int' and 'B.P: Int'")]
    [InlineData("open class E : A; class C : E(), B", "SILK2198 3:25: 'C' does not implement 'B.F(): Int' and 'B.P: Int'")]
    [InlineData("abstract class C : B")]
    [InlineData("class C : B { override func F() = 1; override let P: Int = 2 }")]
    [InlineData("interface D : B { override func F() = 1; override var P: Int get() = 2 }; class C : D")]
    public void DefaultMadeAbstractAgain_IsMissing(string declarations, params string[] errors)
        => AssertErrors(
            $"interface A {{ func F() = 1; var P: Int get() = 1 }}\ninterface B : A {{ override func F(): Int; override let P: Int }}\n{declarations}{Main}",
            errors);

    /// <summary>
    /// A member of a base class wins over a default, so it must fit it.
    /// </summary>
    [Theory]
    [InlineData("func F() = \"\"", "SILK2225 3:16: 'C' cannot inherit both 'B.F' and 'A.F' because no return type fits both\n2:21: 'B.F' is declared here\n1:20: 'A.F' is declared here")]
    [InlineData("private func F() = \"\"")]
    [InlineData("func F() = 2")]
    [InlineData("func F(n: Int) = \"\"")]
    public void MemberOfTheBaseClass_MustFitTheDefault(string member, params string[] errors)
        => AssertErrors($"interface A {{ func F() = 1 }}\nopen class B {{ {member} }}\nclass C : B(), A{Main}", errors);

    /// <summary>
    /// Members without a common type cannot be overridden together. An interface that extends both is only wrong where one of them is used.
    /// </summary>
    [Fact]
    public void DefaultsWithoutACommonType_CannotBeInheritedTogether()
        => AssertErrors(
            $"interface A {{ func F() = 1 }}\ninterface B {{ func F() = \"\" }}\nclass C : A, B\ninterface D : A, B\nfunc Use(d: D) {{ d.F() }}{Main}",
            $"SILK2225 3:14: 'C' cannot inherit both 'A.F' and 'B.F' because no return type fits both{Notes}\n3:14: To have both, implement them explicitly, as 'override func A.F()' and 'override func B.F()'",
            $"SILK2227 5:20: 'F' is ambiguous between 'A.F' and 'B.F'; convert the value to one of these interfaces first{Notes}");

    // ---- Overrides ----

    /// <summary>
    /// The inferred type of a default is compared with that of the member that overrides or implements it, once both are known.
    /// </summary>
    [Theory]
    [InlineData("interface B : A { override func F() = \"\" }", "2:33: 'F' returns 'String'")]
    [InlineData("interface B : A { override func F(): String = \"\" }", "2:38: 'F' returns 'String'")]
    [InlineData("class C : A { override func F() = \"\" }", "2:29: 'F' returns 'String'")]
    [InlineData("class C : A { override func F(): Any = 1 }", "2:34: 'F' returns 'Any'")]
    [InlineData("interface B : A { override func F() = \"\" }; class C : B { override func F() = 1 }", "2:33: 'F' returns 'String'")]
    [InlineData("class C : A { override func F(): Int = 2 }")]
    [InlineData("interface B : A { override func F(): Int }; class C : B { override func F() = 2 }")]
    public void TypeOfAnOverride_FitsAnInferredOne(string declarations, params string[] errors)
        => AssertErrors(
            $"interface A {{ func F() = 1 }}\n{declarations}{Main}",
            [.. errors.Select(static error => $"SILK2126 {error}, but 'A.F' returns 'Int'; an override returns the same type or a reference type that is a subtype of it\n1:20: 'A.F' is declared here")]);

    /// <summary>
    /// Which member a call means can depend on a type that is inferred from the call itself. The errors name no call as
    /// the reason, because the lookup needs the type and no call does.
    /// </summary>
    [Fact]
    public void DefaultWhoseTypeDependsOnACallThatMayMeanIt_NeedsAType()
        => AssertErrors(
            """
            interface I { func F(): Int = 1 }
            interface J { func F() = Use() }
            interface K : I, J { }
            func Use() = Make().F()
            func Make(): K = Make()
            func Main() { }
            """,
            "SILK2028 2:20: The return type of 'J.F' cannot be inferred because its body depends on it; add a return type annotation",
            "SILK2267 3:18: 'K' inherits 'F' from both 'I' and 'J'; override it to choose one\n1:20: 'I.F' is declared here\n2:20: 'J.F' is declared here",
            "SILK2028 4:6: The return type of 'Use' cannot be inferred because its body depends on it; add a return type annotation");

    [Fact]
    public void DefaultsThatCallEachOther_NeedAType()
        => AssertErrors(
            $"interface A {{ func F() = G(); func G() = F() }}{Main}",
            "SILK2028 1:20: The return type of 'A.F' cannot be inferred because its body depends on it; add a return type annotation\n1:26: 'A.F' calls 'A.G' here",
            "SILK2028 1:36: The return type of 'A.G' cannot be inferred because its body depends on it; add a return type annotation\n1:42: 'A.G' calls 'A.F' here");

    /// <summary>
    /// The class has its own method instead of those of both interfaces, whose types are then not compared.
    /// </summary>
    [Theory]
    [InlineData("class C : A, B { override func F() = \"\" }")]
    [InlineData("open class Base { public open func F() = \"\" }; class C : Base(), A, B")]
    public void DefaultInferredFromTheMethodThatImplementsIt_HasItsType(string declarations)
        => AssertErrors($"interface A {{ func F(): String }}\ninterface B {{ func F() = C().F() }}\n{declarations}{Main}");

    [Fact]
    public void OverrideInAnInterface_FitsTheAccessors()
        => AssertErrors(
            $"interface A {{ var P: Int get() = 1 set(v) {{ }}; var Q: Int get() = 1 }}\ninterface B : A {{ override var P: Int get() = 2; override var Q: Int get() = 2 set(v) {{ }} }}{Main}",
            "SILK2211 2:32: Property 'P' must have a setter because 'A.P' has one\n1:19: 'A.P' is declared here");

    // ---- Default values ----

    private const string TwoDeclarations = $"takes default values from both 'A.F' and 'B.F'; only one of them may declare defaults{Notes}";

    /// <summary>
    /// A member that stands for two methods with default values is an error, whether it is an override or inherited.
    /// </summary>
    [Theory]
    [InlineData("class C : A, B { override func F(n: Int) { } }", "3:32")]
    [InlineData("interface C : A, B { override func F(n: Int) }", "3:36")]
    [InlineData("open class E { func F(n: Int) { } }; class C : E(), A, B", "3:56")]
    [InlineData("open class E { func F(n: Int = 3) { } }; class C : E(), A", "3:57", "E", "A", "3:21", "1:20")]
    [InlineData("open class E : A { override func F(n: Int) { } }; class C : E(), B", "3:66")]
    [InlineData("open class E : A { override func F(n: Int) { } }; class C : E(), B { override func F(n: Int) { } }", "3:84")]
    [InlineData("abstract class E : A, B; class C : E() { override func F(n: Int) { } }", "3:16")]
    [InlineData("interface D : A, B { override func F(n: Int) }; class C : D { override func F(n: Int) { } }", "3:36")]
    public void DefaultValuesFromTwoDeclarations_AreReportedOnce(
        string declarations, string at, string first = "A", string second = "B", string firstAt = "1:20", string secondAt = "2:20")
        => AssertErrors(
            $"interface A {{ func F(n: Int = 1) }}\ninterface B {{ func F(n: Int = 2) }}\n{declarations}{Main}",
            $"SILK2268 {at}: 'F' takes default values from both '{first}.F' and '{second}.F'; only one of them may declare defaults\n{firstAt}: '{first}.F' is declared here\n{secondAt}: '{second}.F' is declared here");

    /// <summary>
    /// One declaration reached through several interfaces is no conflict, and neither is a second one without default values.
    /// </summary>
    [Theory]
    [InlineData("interface L : A; interface R : A; class C : L, R { override func F(n: Int) { } }")]
    [InlineData("interface L : A { override func F(n: Int) }; interface R : A { override func F(n: Int) }; class C : L, R { override func F(n: Int) { } }")]
    [InlineData("interface N { func F(n: Int) }; class C : N, A { override func F(n: Int) { } }")]
    [InlineData("open class E { func F(n: Int) { } }; class C : E(), A")]
    public void DefaultValuesOfOneDeclaration_AreInherited(string declarations)
        => AssertErrors($"interface A {{ func F(n: Int = 1) }}\n{declarations}\nfunc Use(c: C, a: A) {{ c.F(); a.F(); c.F(n: 2) }}{Main}");

    /// <summary>
    /// An inherited member has the default values of the interface only in the class that has the interface, and its own
    /// parameter names.
    /// </summary>
    [Fact]
    public void DefaultValuesOfAnInheritedMember_AreThoseOfTheClass()
        => AssertErrors(
            $"interface A {{ func F(x: Int = 1) }}\nopen class P {{ func F(a: Int) {{ }} }}\nclass C : P(), A\nfunc Use(c: C, p: P) {{ c.F(); c.F(a: 2); c.F(x: 2); p.F() }}{Main}",
            "SILK2047 4:46: 'P.F' has no parameter named 'x'",
            "SILK2050 4:57: No argument for parameter 'a' of 'P.F'");

    /// <summary>
    /// On <c>super</c>, code that cannot see an override in an interface has only what the overridden member says, and
    /// errors name that one.
    /// </summary>
    [Fact]
    public void HiddenOverrideOnSuper_IsNamedByWhatItOverrides()
        => AssertErrors(
            $$"""
            open class Animal
            interface Top { func F(): Animal = Animal(); var P: Int get() = 1; func A(); let B: Int; var C: Int get() = 1 }
            interface Other : Top { override var C: Int get() = 3 }
            class Outer {
                private class Dog : Animal() { func Bark() { } }
                private interface Hidden : Top { override func F(): Dog = Dog(); override var P: Int get() = 2 set(v) { }; override func A(); override let B: Int; override var C: Int get() = 2 }
                abstract class Shown : Hidden
            }
            abstract class Sub : Outer.Shown() { func G() { super.F().Bark(); super.P = 2; super.A(); Print(super.B) } }
            abstract class Both : Outer.Shown(), Other { override var C: Int get() = super.C }{{Main}}
            """,
            "SILK2065 9:59: The type 'Animal' has no member named 'Bark'",
            "SILK2085 9:73: Cannot assign to 'Top.P' because it has no setter",
            "SILK2234 9:86: Cannot call 'Shown.A' with 'super' because it is abstract\n9:86: 'Shown' leaves 'Hidden.A' to its subclasses, which must override 'Shown.A'",
            "SILK2234 9:103: Cannot call 'Shown.B' with 'super' because it is abstract\n9:103: 'Shown' leaves 'Hidden.B' to its subclasses, which must override 'Shown.B'",
            "SILK2269 10:80: 'super.C' could mean 'Other.C' or 'Top.C'; name one with 'super<Other>' or 'super<Outer.Shown>'\n3:38: 'Other.C' is declared here\n2:94: 'Top.C' is declared here");

    /// <summary>
    /// A default on <c>super</c> does not have the default values of an interface that it does not override.
    /// </summary>
    [Theory]
    [InlineData("super")]
    [InlineData("super<A>")]
    public void DefaultOnSuper_HasNoDefaultValuesOfAnotherInterface(string super)
        => AssertErrors(
            $"interface A {{ func F(n: Int): Int = n }}\ninterface B {{ func F(n: Int = 5): Int }}\nclass C : A, B {{\noverride func F(n: Int): Int = {super}.F() }}{Main}",
            $"SILK2050 4:{super.Length + 35}: No argument for parameter 'n' of 'A.F'");

    /// <summary>
    /// A cycle of inference runs along the method that the binding after a trial chooses, not the one that the trial chose while
    /// its type, which does not fit the interface, was not known yet.
    /// </summary>
    [Fact]
    public void CycleThroughACallThatATrialBoundToAnotherMethod_IsReportedWhereItRuns()
        => AssertErrors(
            """
            interface B { func F(n: Int = 8): String; func G(n: Int = 8): String }
            interface J : B { override func B.F(n: Int) = "J"; override func B.G(n: Int) = "J" }
            open class V { func G() = D().T() }
            open class X : V() { func F(n: Int) = "${D().T()}"; func G(n: Int) = Make(n) }
            func Make(n: Int): Any = n
            class D : X(), J { func T() = Id(true ? self.G() : "x") }
            func Id(s: Any) = "one"
            func Id(s: String, n: Int) = "two"
            func Main() { }
            """,
            "SILK2028 3:21: The return type of 'V.G' cannot be inferred because its body depends on it; add a return type annotation\n3:27: 'V.G' calls 'D.T' here",
            "SILK2028 6:25: The return type of 'D.T' cannot be inferred because its body depends on it; add a return type annotation\n6:41: 'D.T' calls 'V.G' here");

    /// <summary>
    /// A known limit: the type of <c>Base.Id</c> is inferred from the call of <c>Name</c>, before the type of <c>Base.Name</c> is
    /// known. That method then counts as one that implements <c>Named.Name</c> and has its default value. With a written type, the
    /// call means <c>Plain.Name</c>.
    /// </summary>
    [Theory]
    [InlineData("", "SILK2050 8:52: No argument for parameter 'n' of 'Base.Name'")]
    [InlineData(": Any")]
    public void CallWithoutAnArgument_WhileTheTypeOfTheMethodIsUnknown_UsesTheDefaultValue(string type, params string[] errors)
        => AssertErrors(
            $$"""
            interface Named { func Id(n: Int = 1): String; func Name(n: Int = 1): String }
            interface Fixed : Named { override func Named.Id(n: Int) = "fixed"; override func Named.Name(n: Int) = "fixed" }
            open class Plain { func Name() = "plain" }
            open class Base : Plain() {
                func Id(n: Int) = Tag().Label()
                func Name(n: Int){{type}} = Boxed(n)
            }
            class Tag : Base(), Fixed { func Label() = "${Name()}" }
            func Boxed(n: Int): Any = n
            func Main() { }
            """,
            errors);

    /// <summary>
    /// The same limit where the class has another overload that fits without an argument.
    /// </summary>
    [Theory]
    [InlineData("", "SILK2056 8:47: The call to 'Base.Name' is ambiguous between 2 overloads\n5:10: Candidate: Base.Name(n: Int)\n6:10: Candidate: Base.Name(s: String)")]
    [InlineData(": Any")]
    public void CallWithoutAnArgument_WhileTheTypeOfAnOverloadIsUnknown_IsAmbiguous(string type, params string[] errors)
        => AssertErrors(
            $$"""
            interface Named { func Id(n: Int = 1): String; func Name(n: Int = 1): String }
            interface Fixed : Named { override func Named.Id(n: Int) = "fixed"; override func Named.Name(n: Int) = "fixed" }
            open class Base {
                func Id(n: Int) = Tag().Label()
                func Name(n: Int){{type}} = Boxed(n)
                func Name(s: String = "a") = "plain"
            }
            class Tag : Base(), Fixed { func Label() = "${Name()}" }
            func Boxed(n: Int): Any = n
            func Main() { }
            """,
            errors);

    /// <summary>
    /// A chain of interfaces that override one method is checked in a time that does not double with each of them.
    /// </summary>
    [Fact]
    public void LongChainOfOverrides_IsBoundQuickly()
    {
        const int Length = 60;
        var chain = Enumerable.Range(1, Length).Select(static i => $"interface I{i} : I{i - 1} {{ override func F(n: Int) {{ }} }}\n");
        AssertNoDiagnostics($"interface I0 {{ func F(n: Int = 1) }}\n{string.Concat(chain)}class C : I{Length}\nfunc Use(c: C) {{ c.F() }}{Main}");
    }

    [Fact]
    public void OverrideInAnInterface_DeclaresNoDefaultValues()
        => AssertErrors(
            $"interface A {{ func F(n: Int = 1) }}\ninterface B : A {{ override func F(n: Int = 2) }}{Main}",
            "SILK2199 2:44: Parameter 'n' cannot have a default value in an override; the overridden member declares the defaults\n1:20: 'A.F' is declared here");

    /// <summary>
    /// An interface can extend two whose methods have default values. Only a call that uses them can mean either.
    /// </summary>
    [Fact]
    public void CallThatOmitsAnArgument_IsAmbiguousBetweenDefaultValues()
        => AssertErrors(
            $"interface A {{ func F(n: Int = 1) }}\ninterface B {{ func F(n: Int = 2) }}\ninterface C : A, B\nfunc Use(c: C) {{ c.F(3)\nc.F() }}{Main}",
            $"SILK2227 5:3: 'F' is ambiguous between 'A.F' and 'B.F'; convert the value to one of these interfaces first{Notes}");

    // ---- super ----

    private const string Ambiguous = $"could mean 'A.F' or 'B.F'; name one with 'super<A>' or 'super<B>'{Notes}";

    /// <summary>
    /// Plain <c>super</c> looks in the base classes, and then for the only default of the interfaces.
    /// </summary>
    [Theory]
    [InlineData("class C : A, B { override func F() = super.F() }", "3:44")]
    [InlineData("class C : A, B { override func F() = super<A>.F() + super<B>.F() }")]
    [InlineData("open class E : A, B { override func F() = 3 }; class C : E() { override func F() = super<E>.F() }")]
    [InlineData("open class E { func F() = 1 }; class C : E(), A, B { func G() = super.F() }")]
    [InlineData("class C : A, D { override func F() = super.F() }")]
    [InlineData("class C : D, A { override func F() = super.F() }")]
    [InlineData("interface G : A { override func F() = 5 }; class C : A, G { override func F() = super.F() }")]
    [InlineData("open class E : A; class C : E() { override func F() = super.F() }")]
    public void PlainSuper_NeedsOneDefault(string declarations, params string[] ambiguous)
        => AssertErrors(
            $"interface A {{ func F() = 1 }}\ninterface B {{ func F() = 2 }}\n{declarations}\ninterface D {{ func F(): Int }}{Main}",
            [.. ambiguous.Select(static at => $"SILK2269 {at}: 'super.F' {Ambiguous}")]);

    [Fact]
    public void PlainSuper_FindsTheDefaultOfABaseClassToo()
        => AssertErrors(
            $"interface A {{ func F() = 1 }}\ninterface B {{ func F() = 2 }}\nopen class E : A; class C : E(), B {{ override func F() = super.F() }}{Main}",
            "SILK2269 3:64: 'super.F' could mean 'B.F' or 'A.F'; name one with 'super<B>' or 'super<E>'\n2:20: 'B.F' is declared here\n1:20: 'A.F' is declared here");

    [Fact]
    public void PlainSuper_ListsEveryDefaultThatFits()
        => AssertErrors(
            $$"""
            interface A { func F(n: Int) = 1; var P: Int get() = 1 set(v) { } }
            interface B { func F(n: Int) = 2; var P: Int get() = 2 set(v) { } }
            interface C { func F(n: Int) = 3; func F(s: String) = 4 }
            class D : A, B, C {
                override func F(n: Int) = super.F(n) + super.F("")
                override var P: Int
                    get() = super.P
                    set(v) { super.P = super<B>.P }
            }{{Main}}
            """,
            "SILK2269 5:37: 'super.F' could mean 'A.F', 'B.F' or 'C.F'; name one with 'super<A>', 'super<B>' or 'super<C>'\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here\n3:20: 'C.F' is declared here",
            "SILK2269 7:23: 'super.P' could mean 'A.P' or 'B.P'; name one with 'super<A>' or 'super<B>'\n1:39: 'A.P' is declared here\n2:39: 'B.P' is declared here",
            "SILK2269 8:24: 'super.P' could mean 'A.P' or 'B.P'; name one with 'super<A>' or 'super<B>'\n1:39: 'A.P' is declared here\n2:39: 'B.P' is declared here");

    [Fact]
    public void SuperOfAMemberMadeAbstractAgain_IsAnError()
        => AssertErrors(
            $"interface A {{ func F() = 1 }}\ninterface B : A {{ override func F(): Int }}\nclass C : B {{ override func F() = super.F() }}{Main}",
            "SILK2234 3:41: Cannot call 'B.F' with 'super' because it is abstract");

    // ---- Construction ----

    /// <summary>
    /// A default can use every member of the object, so it is not used before the properties of the class are assigned,
    /// also where a base class has the interface.
    /// </summary>
    [Fact]
    public void DefaultInConstruction_NeedsTheWholeObject()
        => AssertErrors(
            $$"""
            interface A { func F() = P; let P: Int; var Q: Int get() = P }
            class C : A {
                override let P: Int
                init { F(); Q; super.F(); super.Q; P = 1; F(); Q }
            }
            open class D : A { override final let P: Int = 1; init { super.F() } }
            class E : D() { let R: Int; init { Print(P); Print(Q); R = 1 } }{{Main}}
            """,
            "SILK2144 4:12: 'F' cannot be used until property 'P' is assigned",
            "SILK2144 4:17: 'Q' cannot be used until property 'P' is assigned",
            "SILK2144 4:26: 'F' cannot be used until property 'P' is assigned",
            "SILK2144 4:37: 'Q' cannot be used until property 'P' is assigned",
            "SILK2144 7:52: 'Q' cannot be used until property 'R' is assigned");
}
