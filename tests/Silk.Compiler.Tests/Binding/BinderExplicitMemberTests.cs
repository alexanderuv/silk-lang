using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The members that implement one of an interface explicitly (rule 4.10.6): what they can be, which members the type then has,
/// and what they settle.
/// </summary>
public sealed class BinderExplicitMemberTests
{
    private const string Main = "\nfunc Main() { }";
    private const string Interface = "interface A { func F(n: Int = 1); let P: Int; var Q: Int }\n";
    private const string FIsHere = "\n1:20: 'A.F' is declared here";
    private const string PIsHere = "\n1:39: 'A.P' is declared here";
    private const string QIsHere = "\n1:51: 'A.Q' is declared here";

    // ---- What an explicit member can be ----

    [Theory]
    [InlineData("class C : A")]
    [InlineData("open class C : A")]
    [InlineData("abstract class C : A")]
    [InlineData("struct C : A")]
    [InlineData("interface C : A")]
    public void EveryMemberOfAnInterface_CanBeImplementedExplicitly(string type)
        => AssertNoDiagnostics($"{Interface}{type} {{ override func A.F(n: Int) {{ }}\noverride var A.P: Int get() = 1\noverride var A.Q: Int get() = 1 set(v) {{ }} }}{Main}");

    [Theory]
    [InlineData("override let A.P: Int = 1; override var A.Q = 2")]
    [InlineData("override var A.P: Int get() = 1\noverride var A.Q: Int = 1 get() = field set(v) { field = v }")]
    [InlineData("override let N.A.P: Int = 1; override var A.Q: Int = 2")]
    public void PropertyWithABackingField_NeedsAnInitializer(string properties)
        => AssertNoDiagnostics($"namespace N\n{Interface}class C : A {{ override func N.A.F(n: Int) {{ }}; {properties} }}{Main}");

    [Theory]
    [InlineData("func A.F(n: Int) { }", "SILK2310 3:8: 'A.F' must be marked 'override' because it implements an interface member" + FIsHere)]
    [InlineData("let A.P: Int = 1", "SILK2310 3:7: 'A.P' must be marked 'override' because it implements an interface member" + PIsHere)]
    [InlineData("override func B.G() { }", "SILK2311 3:15: 'C' does not list 'B', so it cannot implement 'B.G'")]
    [InlineData("override let B.R: Int = 1", "SILK2311 3:14: 'C' does not list 'B', so it cannot implement 'B.R'")]
    [InlineData("override func Base.F() { }", "SILK2312 3:15: Only an interface can stand before the name of a member, and 'Base' is not one")]
    [InlineData("override func Int.F() { }", "SILK2312 3:15: Only an interface can stand before the name of a member, and 'Int' is not one")]
    [InlineData("override func A.Nope() { }", "SILK2313 3:17: 'A' has no member that 'A.Nope' could implement")]
    [InlineData("func A.Nope() { }", "SILK2313 3:8: 'A' has no member that 'A.Nope' could implement")]
    [InlineData("override func A.F() { }", "SILK2313 3:17: 'A' has no member that 'A.F' could implement; 'A' declares 'F(n: Int)'" + FIsHere)]
    [InlineData("override let A.F: Int = 1", "SILK2313 3:16: 'A' has no member that 'A.F' could implement; 'A' declares 'F(n: Int)'" + FIsHere)]
    [InlineData("override func A.P() { }", "SILK2313 3:17: 'A' has no member that 'A.P' could implement; 'A' declares 'P: Int'" + PIsHere)]
    [InlineData("override func Unknown.F() { }", "SILK2014 3:15: The type 'Unknown' could not be found")]
    [InlineData("func Unknown.F() { }", "SILK2014 3:6: The type 'Unknown' could not be found")]
    [InlineData("override func A<Int>.F() { }", "SILK2015 3:15: A generic type is not yet supported by the compiler")]
    [InlineData("func B.G() { }", "SILK2015 3:6: An extension function is not yet supported by the compiler")]
    [InlineData("func String.G() { let n: Int = \"\" }", "SILK2015 3:6: An extension function is not yet supported by the compiler")]
    [InlineData("var String.R: Int get() = 1", "SILK2015 3:5: An extension property is not yet supported by the compiler")]
    [InlineData("override func A.F<T>() { }", "SILK2015 3:18: A generic method is not yet supported by the compiler")]
    public void MemberThatImplementsNothing_IsReportedOnce(string member, string error)
        => AssertErrors($"{Interface}abstract class C : A {{\n{member} }}\ninterface B {{ func G(); let R: Int }}\nopen class Base {{ func F() {{ }} }}{Main}", error);

    [Theory]
    [InlineData("override func A.F() { }", "")]
    [InlineData("override func A.F(b: Bool) { }", "")]
    [InlineData("override func A.F(n: Int, b: Bool) { }", "; 'A' declares 'F(n: Int, m: Int)'")]
    public void ExplicitMemberThatFitsNoOverload_IsToldTheOnlyOneWithAsManyParameters(string member, string declared)
        => AssertErrors(
            $"interface A {{ func F(n: Int) {{ }}; func F(s: String) {{ }}; func F(n: Int, m: Int) {{ }} }}\nclass C : A {{\n{member} }}{Main}",
            $"SILK2313 3:17: 'A' has no member that 'A.F' could implement{declared}\n1:20: 'A.F' is declared here\n1:40: 'A.F' is declared here\n1:63: 'A.F' is declared here");

    /// <summary>
    /// The class lists the interface <c>A</c>, and through it <c>Z</c>, but not that of its base class. Each interface has only
    /// the members that it declares.
    /// </summary>
    [Fact]
    public void Interface_IsOneThatTheTypeListsItself()
        => AssertErrors(
            """
            interface Z { func G() }
            interface A : Z { func F(); private func Hidden() { } }
            open class Base : Z { override func Z.G() { } }
            class C : Base(), A { override func Z.G() { }; override func A.F() { } }
            class D : Base() { override func Z.G() { } }
            class E : A { override func A.G() { }; override func A.F() { }; override func A.Hidden() { } }
            interface B : A { override func B.F() { } }
            func Main() { }
            """,
            "SILK2311 5:34: 'D' does not list 'Z', so it cannot implement 'Z.G'",
            "SILK2311 7:33: 'B' does not list 'B', so it cannot implement 'B.F'",
            "SILK2313 6:31: 'A' has no member that 'A.G' could implement; 'Z' declares 'G()'\n1:20: 'Z.G' is declared here",
            "SILK2313 6:81: 'A' has no member that 'A.Hidden' could implement");

    /// <summary>
    /// The member of the interface says which type the value has (rule 4.10.6). Where it is not known, neither is the type.
    /// </summary>
    [Theory]
    [InlineData("class C { override func A.H() = VALUE }", "SILK2311 2:25: 'C' does not list 'A', so it cannot implement 'A.H'")]
    [InlineData("class C { override let A.P = VALUE }", "SILK2311 2:24: 'C' does not list 'A', so it cannot implement 'A.P'")]
    [InlineData("class C { override func B.H() = VALUE }", "SILK2014 2:25: The type 'B' could not be found")]
    [InlineData("class C : A { override func A.G() = VALUE; override func A.H() = 1; override let A.P = 1 }", "SILK2313 2:31: 'A' has no member that 'A.G' could implement")]
    public void ValueOfAnUnknownType_NeedsNoTypeOfItsOwn(string type, string error)
    {
        foreach (var value in new[] { "true ? 1 : \"a\"", "if true { 1 } else { \"a\" }", "when { true -> 1; else -> \"a\" }", ".Red" })
            AssertErrors($"interface A {{ func H(): Any; let P: Any }}\n{type.Replace("VALUE", value)}{Main}", error);
    }

    [Fact]
    public void Modifiers_CannotSayWhereItIsUsedOrOverridden()
        => AssertErrors(
            """
            interface A { func F(); func G(); func H(); func I(); func J(); func K(); var P: Int }
            abstract class C : A {
                open override func A.F() { }
                private override func A.G() { }
                public private override func A.H() { }
                abstract override func A.I()
                final override func A.J() { }
                protected func A.K() { }
                internal override var A.P: Int = 1
                    private set
            }
            struct S : A {
                abstract override func A.F()
                override mutating func A.G() { }
                public override func A.H() { }
                override func A.I() { }
                override func A.J() { }
                override func A.K() { }
                override var A.P: Int
                    get() = 1
                    public mutating set(v) { }
            }
            interface I : A { private override func A.F() { }; open override var A.P: Int get() = 1 set(v) { }; override mutating func A.G() { } }
            func Main() { }
            """,
            "SILK2314 3:5: 'A.F' cannot be 'open', because it can be used only through 'A'",
            "SILK2314 4:5: 'A.G' cannot be 'private', because it can be used only through 'A'",
            "SILK2314 5:5: 'A.H' cannot be 'public', because it can be used only through 'A'",
            "SILK2314 5:12: 'A.H' cannot be 'private', because it can be used only through 'A'",
            "SILK2314 6:5: 'A.I' cannot be 'abstract', because it can be used only through 'A'",
            "SILK2314 7:5: 'A.J' cannot be 'final', because it can be used only through 'A'",
            "SILK2314 8:5: 'A.K' cannot be 'protected', because it can be used only through 'A'",
            "SILK2314 9:5: 'A.P' cannot be 'internal', because it can be used only through 'A'",
            "SILK2314 10:9: 'A.P' cannot be 'private', because it can be used only through 'A'",
            "SILK2314 13:5: 'A.F' cannot be 'abstract', because it can be used only through 'A'",
            "SILK2314 15:5: 'A.H' cannot be 'public', because it can be used only through 'A'",
            "SILK2314 21:9: 'A.P' cannot be 'public', because it can be used only through 'A'",
            "SILK2314 23:19: 'A.F' cannot be 'private', because it can be used only through 'A'",
            "SILK2314 23:52: 'A.P' cannot be 'open', because it can be used only through 'A'",
            "SILK2061 23:110: 'mutating' applies only to struct members");

    [Theory]
    [InlineData("class", "SILK2318 3:16: 'A.P' must have an initializer or an accessor with a body, because no other code can give it a value")]
    [InlineData("struct", "SILK2318 3:16: 'A.P' must have an initializer or an accessor with a body, because no other code can give it a value")]
    [InlineData("interface", "SILK2104 3:16: 'A.P' must have a body")]
    public void MissingBody_IsAnError(string kind, string ofProperty)
        => AssertErrors(
            $"{Interface}{kind} C : A {{ override func A.F(n: Int)\noverride let A.P: Int\noverride var A.Q: Int get() = 1 set(v) {{ }} }}{Main}",
            $"SILK2104 2:{kind.Length + 26}: 'A.F' must have a body",
            ofProperty);

    /// <summary>
    /// The object cannot be used until every property with a backing field is assigned (rule 4.6.3), an explicit one included.
    /// </summary>
    [Theory]
    [InlineData("override var A.Q: Int = 1", "")]
    [InlineData("override var A.Q = 1", "")]
    [InlineData("override var A.Q: Int = 1 get() = field", " set(v) { field = v }")]
    [InlineData("override var A.Q: Int = 1 get() = 2", " set(v) { field = v }")]
    public void Object_CannotBeUsedBeforeItsExplicitPropertyIsAssigned(string property, string setter)
        => AssertErrors(
            $$"""
            interface A { var Q: Int }
            class C : A {
                init { Print((self as A).Q); F() }
                {{property}}{{setter}}
                func F() { }
                init { Print((self as A).Q); F() }
            }
            struct S : A {
                init { Print((self as A).Q); F() }
                {{property}}{{(setter == "" ? "" : " mutating" + setter)}}
                func F() { }
                init { Print((self as A).Q); F() }
            }
            func Main() { }
            """,
            "SILK2144 3:19: 'self' cannot be used until property 'A.Q' is assigned",
            "SILK2144 3:34: 'F' cannot be used until property 'A.Q' is assigned",
            "SILK2144 9:19: 'self' cannot be used until property 'A.Q' is assigned",
            "SILK2144 9:34: 'F' cannot be used until property 'A.Q' is assigned");

    [Theory]
    [InlineData("class")]
    [InlineData("struct")]
    public void InitializerOfAnExplicitProperty_CannotUseTheObject(string kind)
        => AssertErrors(
            $$"""
            interface A { let P: String; let Q: Int }
            {{kind}} C : A {
                override let A.P: String = F()
                let P: Int = 1
                override let A.Q = P + (self as A).Q
                func F(): String = (self as A).P + "1"
            }
            func Main() { }
            """,
            "SILK2144 3:32: 'F' cannot be used until property 'A.P' is assigned",
            "SILK2144 5:29: 'self' cannot be used until property 'A.Q' is assigned");

    /// <summary>
    /// Only the missing value of the property is reported, not also that the object is used before it has one.
    /// </summary>
    [Theory]
    [InlineData("class")]
    [InlineData("struct")]
    public void ExplicitPropertyWithoutAnInitializer_IsReportedOnce(string kind)
        => AssertErrors(
            $$"""
            interface A { let P: Int; var Q: Int }
            {{kind}} C : A {
                init { Print((self as A).P); F() }
                override let A.P: Int
                override var A.Q: Int get() = field set(v) { }
                init(n: Int) { F() }
                func F() { }
            }
            func Main() { }
            """,
            "SILK2318 4:20: 'A.P' must have an initializer or an accessor with a body, because no other code can give it a value",
            "SILK2137 5:20: Property 'A.Q' must have an initializer because it has a backing field and a custom setter");

    /// <summary>
    /// The error in the declaration hides what the property is, so nothing is reported about the uses of the object before it.
    /// </summary>
    [Theory]
    [InlineData("override let A.P: Unknown = 1", "SILK2014 5:23: The type 'Unknown' could not be found")]
    [InlineData("override let A.R: Int = 1", "SILK2313 5:20: 'A' has no member that 'A.R' could implement")]
    public void ExplicitPropertyWithAnError_CausesNoOtherErrors(string property, string error)
        => AssertErrors(
            $$"""
            interface A { var P: Int get() = 0 }
            class C : A {
                func F() { }
                init { Print((self as A).P); F() }
                {{property}}
            }
            func Main() { }
            """,
            error);

    /// <summary>
    /// A plain property of the same name is another one, and assigning it does not assign the explicit one.
    /// </summary>
    [Fact]
    public void PlainPropertyOfTheSameName_IsAssignedApart()
        => AssertErrors(
            """
            interface A { let P: Int }
            class Valid : A {
                let P: Int
                override let A.P: Int = 1
                init { P = 2; F() }
                func F() { }
            }
            class Early : A {
                let P: Int
                init { P = 2; F() }
                override let A.P: Int = P
                func F() { }
            }
            class Unassigned : A { let P: Int; override let A.P: Int = 1 }
            class Read : A { let P: Int; override let A.P: Int = P; init { P = 1 } }
            func Main() { }
            """,
            "SILK2138 14:28: Property 'P' must be assigned by an initializer or an 'init' block",
            "SILK2143 15:54: Property 'P' must be assigned before it is used",
            "SILK2144 10:19: 'F' cannot be used until property 'A.P' is assigned");

    [Theory]
    [InlineData("class")]
    [InlineData("struct")]
    [InlineData("interface")]
    public void PropertyWithoutATypeAndABody_IsReportedOnce(string kind)
        => AssertErrors(
            $"interface A {{ let P: Int }}\n{kind} C : A {{\noverride let A.P }}{Main}",
            "SILK2130 3:16: Property 'A.P' must have a type annotation because it has no initializer");

    [Theory]
    [InlineData("override func A.F(n: Int = 2) { }", "SILK2199 3:28: Parameter 'n' cannot have a default value in an override; the overridden member declares the defaults" + FIsHere)]
    [InlineData("override func A.F(n: Int): Int = 1", "SILK2126 3:28: 'F' returns 'Int', but 'A.F' returns 'Unit'; an override returns the same type or a reference type that is a subtype of it" + FIsHere)]
    [InlineData("override let A.P = \"\"", "SILK2009 3:20: Cannot convert type 'String' to 'Int'")]
    [InlineData("override func A.F(n: Int) = 1", "SILK2009 3:29: Cannot convert type 'Int' to 'Unit'")]
    [InlineData("override var A.P: Int = 1", "SILK2316 3:16: 'A.P' cannot have a setter, because the interface property has none" + PIsHere)]
    [InlineData("override var A.P: Int get() = 1 set(v) { }", "SILK2316 3:33: 'A.P' cannot have a setter, because the interface property has none" + PIsHere)]
    [InlineData("override let A.Q: Int = 1", "SILK2211 3:16: Property 'Q' must be declared with 'var' because 'A.Q' has a setter" + QIsHere)]
    [InlineData("override var A.Q: String = \"\"", "SILK2210 3:19: Property 'Q' must have type 'Int' like 'A.Q', because it has a setter" + QIsHere)]
    public void MemberThatDoesNotFit_IsReportedOnce(string member, string error)
        => AssertErrors($"{Interface}abstract class C : A {{\n{member} }}{Main}", error);

    [Fact]
    public void SecondImplementationOfAMember_IsAnError()
        => AssertErrors(
            """
            interface Z { func F() }
            interface A : Z { override func F(); func F(n: Int); let P: Int }
            class C : A {
                override func A.F() { }
                override func A.F(n: Int) { }
                override func Z.F() { let n: Int = "" }
                override func A.F() { }
                override let A.P: Int = 1
                override let A.P: Int = 2
            }
            func Main() { }
            """,
            "SILK2320 6:21: 'C' already implements 'A.F' explicitly\n4:21: 'C.A.F' is declared here",
            "SILK2320 7:21: 'C' already implements 'A.F' explicitly\n4:21: 'C.A.F' is declared here",
            "SILK2320 9:20: 'C' already implements 'A.P' explicitly\n8:20: 'C.A.P' is declared here",
            "SILK2009 6:40: Cannot convert type 'String' to 'Int'");

    [Fact]
    public void PropertyOfAPrimaryConstructor_CannotBeExplicit()
        => AssertErrors(
            $"{Interface}class C(override let A.P: Int, private var Missing.Q: Int = 1) : A {{ override func A.F(n: Int) {{ }} }}\nfunc Main() {{ let c = C(1); c.P }}",
            "SILK2317 2:24: 'A.P' cannot be declared in a primary constructor; declare it in the body of 'C'",
            "SILK2317 2:52: 'Missing.Q' cannot be declared in a primary constructor; declare it in the body of 'C'");

    /// <summary>
    /// What the parser abandoned may be the member that is missing.
    /// </summary>
    [Theory]
    [InlineData("override func A.F( { }")]
    [InlineData("override func Outer.A.F(: Int) { }")]
    [InlineData("override let A.F: = 1")]
    [InlineData("override var A.F: Int = )")]
    public void AbandonedMember_IsNotReportedAsMissing(string member)
        => AssertSyntaxErrors(1, $"interface A {{ func F() }}\nclass C : A {{ {member} }}\nfunc Main() {{ C().F() }}");

    // ---- Use ----

    /// <summary>
    /// The member is none of the type, of its subclasses, or of the types that have an interface with it.
    /// </summary>
    [Fact]
    public void Use_NeedsTheInterface()
    {
        const string C = "\n2:36: 'C.A.F' is declared here";
        const string P = "\n3:16: 'C.A.P' is declared here";
        AssertErrors(
            """
            interface A { func F(); let P: Int }
            open class C : A { override func A.F() { }
            override let A.P: Int = 1
            func T() { F(); self.F(); P; (self as A).F(); let f = F } }
            class D : C() { func U() { F(); super.F(); super.P; self.P } }
            interface I : A { override func A.F() { }; func V() { F() } }
            class E : I { override let P: Int = 1; func W() { super.F(); super<I>.F() } }
            struct S : I { override let P: Int = 1 }
            func Main() {
            C().F(); C().P; C().F
            D().F(); (D() as A).F(); (D() as A).P
            E().F(); (E() as I).F(); S().F(); (S() as A).F()
            C().P = 1
            C.F()
            }
            """,
            $"SILK2315 4:12: {F("self")}",
            $"SILK2315 4:22: {F("self")}",
            $"SILK2315 4:27: 'C' implements 'A.P' only for 'A'; use it on '(self as A)'{P}",
            $"SILK2315 4:55: {F("self")}",
            $"SILK2315 5:28: {F("self")}",
            $"SILK2315 5:39: {F("self")}",
            $"SILK2315 5:50: 'C' implements 'A.P' only for 'A'; use it on '(self as A)'{P}",
            $"SILK2315 5:58: 'C' implements 'A.P' only for 'A'; use it on '(self as A)'{P}",
            OfI("6:55", "self"),
            OfI("7:57", "self"),
            OfI("7:71", "self"),
            $"SILK2315 10:5: {F("C()")}",
            $"SILK2315 10:14: 'C' implements 'A.P' only for 'A'; use it on '(C() as A)'{P}",
            $"SILK2315 10:21: {F("C()")}",
            $"SILK2315 11:5: {F("D()")}",
            OfI("12:5", "E()"),
            OfI("12:21", "(E() as I)"),
            OfI("12:30", "S()"),
            $"SILK2315 13:5: 'C' implements 'A.P' only for 'A'{P}",
            "SILK2065 14:3: The type 'C' has no member named 'F'");

        static string F(string receiver) => $"'C' implements 'A.F' only for 'A'; use it on '({receiver} as A)'{C}";

        static string OfI(string position, string receiver) => $"SILK2315 {position}: 'I' implements 'A.F' only for 'A'; use it on '({receiver} as A)'\n6:35: 'I.A.F' is declared here";
    }

    /// <summary>
    /// The type can have a plain member of the name, whatever it is, which needs no <c>override</c>.
    /// </summary>
    [Theory]
    [InlineData("func F() { }", "c.F()")]
    [InlineData("func F(): String = \"\"", "c.F().Length")]
    [InlineData("func F(n: Int) { }", "c.F(1)")]
    [InlineData("let F: Int = 1", "c.F + 1")]
    [InlineData("private var F: Int = 1", "c")]
    [InlineData("class F", "C.F()")]
    public void PlainMemberOfTheName_IsAMemberOfItsOwn(string member, string use)
        => AssertNoDiagnostics($"interface A {{ func F() }}\nclass C : A {{ override func A.F() {{ }}\n{member} }}\nfunc Main() {{ let c = C(); {use} }}");

    [Fact]
    public void TypeThatCannotBeUsed_IsNotNamedAsTheWayToTheMember()
        => AssertErrors(
            """
            class Outer { private interface A { func F() }
            class C : A { override func A.F() { }; func T() { F() } } }
            func Main() { Outer.C().F() }
            """,
            "SILK2315 2:51: 'C' implements 'A.F' only for 'A'; use it on '(self as A)'\n2:31: 'C.A.F' is declared here",
            "SILK2066 3:25: 'F' is private and cannot be used here");

    // ---- What it settles ----

    [Theory]
    [InlineData("override func A.F(): Int = 1; override func B.F(): String = \"\"; override func A.X(): Int = 1; override let B.X: Int = 1")]
    [InlineData("override func A.F(): Int = 1; override func F(): String = \"\"; override func A.X(): Int = 1; override let X: Int = 1")]
    [InlineData("override func B.F(): String = \"\"; override func F(): Int = 1; override let B.X: Int = 1; override func X(): Int = 1")]
    [InlineData("override func A.F(): Int = 1; override func F() = \"\"; override func A.X() = 1; override let X = 1")]
    public void ConflictOfTwoInterfaces_IsSettled(string members)
    {
        foreach (var type in new[] { "class", "struct" })
            AssertNoDiagnostics($"interface A {{ func F(): Int; func X(): Int }}\ninterface B {{ func F(): String; let X: Int }}\n{type} C : A, B {{ {members} }}{Main}");
    }

    /// <summary>
    /// Without an explicit member, the errors stay, and the interface whose member is left is named.
    /// </summary>
    [Fact]
    public void ConflictWithoutAnImplementationOfEach_IsAnError()
        => AssertErrors(
            """
            interface A { func F(): Int }
            interface B { func F(): String }
            interface P { let X: Int }
            interface Q { func X(): Int }
            class None : A, B { override func F(): Int = 1 }
            class One : A, B { override func A.F(): Int = 1 }
            class Unmarked : A, B { override func A.F(): Int = 1; func F(): String = "" }
            class Same : P, Q { override let P.X: Int = 1 }
            class Both : P, Q { override let P.X: Int = 1; override func X(): Int = 1; func T() { X() } }
            class Wrong : A, B { override func A.F(): Int = 1; override func F(): Int = 1 }
            func Main() { }
            """,
            "SILK2225 5:17: 'None' cannot inherit both 'A.F' and 'B.F' because no return type fits both\n1:20: 'A.F' is declared here\n2:20: 'B.F' is declared here\n5:17: To have both, implement 'B.F' explicitly, as 'override func B.F()'",
            "SILK2223 7:60: 'F' must be marked 'override' because it implements 'B.F'\n2:20: 'B.F' is declared here",
            "SILK2126 10:71: 'F' returns 'Int', but 'B.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n2:20: 'B.F' is declared here",
            "SILK2198 6:7: 'One' does not implement 'B.F(): String'",
            "SILK2198 8:7: 'Same' does not implement 'Q.X(): Int'");

    /// <summary>
    /// Two interfaces that both implement a member, one of them explicitly, leave the choice to the type (rule 4.11).
    /// </summary>
    [Fact]
    public void ExplicitDefaultAndAnotherOne_NeedAnImplementation()
        => AssertErrors(
            """
            interface A { func F() }
            interface I : A { override func A.F() { } }
            interface J : A { override func A.F() { } }
            interface K : A { override func F() { } }
            interface L : I { override func F() { } }
            class C : I, J { func T() { F() } }
            abstract class D : I, K
            class E : D()
            class F : I, J { override func A.F() { } }
            class G : I, K { override func F() { } }
            class H : I, L { func T() { F() } }
            interface M : I, J { override func F() { } }
            class N : M, I, J
            func Main() { C().F() }
            """,
            "SILK2267 6:14: 'C' inherits 'F' from both 'I' and 'J'; override it to choose one\n2:35: 'I.A.F' is declared here\n3:35: 'J.A.F' is declared here",
            "SILK2267 7:23: 'D' inherits 'F' from both 'I' and 'K'; override it to choose one\n2:35: 'I.A.F' is declared here\n4:33: 'K.F' is declared here");

    /// <summary>
    /// A member of a base class that does not fit is unrelated to an explicit default, also for a call that needs the default
    /// values of the interface. Beside a plain default it is a conflict (rule 4.11).
    /// </summary>
    [Fact]
    public void UnrelatedMemberOfABaseClass_ConflictsOnlyWithAPlainDefault()
        => AssertErrors(
            """
            interface A { func F(n: Int = 1): String }
            interface Explicit : A { override func A.F(n: Int) = "" }
            interface Plain : A { override func F(n: Int) = "" }
            open class X { func F(n: Int) = n }
            open class Fits { func F(n: Int) = "" }
            class C : X(), Explicit { func T() { F(2); F() } }
            abstract class D0 : X(), Explicit
            class D : D0(), A
            class E : X(), Plain
            class G : Fits(), Explicit { func T() { F() } }
            func Main() { }
            """,
            "SILK2225 9:16: 'E' cannot inherit both 'X.F' and 'Plain.F' because no return type fits both\n4:21: 'X.F' is declared here\n3:37: 'Plain.F' is declared here",
            "SILK2050 6:46: No argument for parameter 'n' of 'X.F'");

    /// <summary>
    /// A subclass cannot override the member. If it lists the interface again, a member with the name and parameters
    /// implements it, unless the type of the member does not fit and nothing marks it.
    /// </summary>
    [Fact]
    public void Subclass_ImplementsItAgainOnlyForAnInterfaceThatItLists()
    {
        const string C = "\n2:36: 'C.A.F' is declared here";
        AssertErrors(
            """
            interface A { func F(); let P: Int }
            open class C : A { override func A.F() { }; override let A.P: Int = 1 }
            class D : C() { override func F() { }; override let P: Int = 1 }
            class E : C() { func F() { }; let P: String = "" }
            class G : C(), A { func F() { }; let P: Int = 1 }
            class H : C(), A { override func F() { }; override let P: Int = 1 }
            class I : C(), A { func F(): Int = 1; let P: String = "" }
            class J : C(), A { override func F(): Int = 1 }
            class K : A { override func A.F() { }; override func F() { }; override let P: Int = 1 }
            func Main() { }
            """,
            $"SILK2319 3:31: 'F' overrides nothing; 'C' implements 'A.F' explicitly{C}",
            "SILK2319 3:53: 'P' overrides nothing; 'C' implements 'A.P' explicitly\n2:60: 'C.A.P' is declared here",
            "SILK2223 5:25: 'F' must be marked 'override' because it implements 'A.F'\n1:20: 'A.F' is declared here",
            "SILK2223 5:38: 'P' must be marked 'override' because it implements 'A.P'\n1:29: 'A.P' is declared here",
            "SILK2126 8:39: 'F' returns 'Int', but 'A.F' returns 'Unit'; an override returns the same type or a reference type that is a subtype of it\n1:20: 'A.F' is declared here",
            "SILK2319 9:54: 'F' overrides nothing; 'K' implements 'A.F' explicitly\n9:31: 'K.A.F' is declared here");
    }

    /// <summary>
    /// A <c>mutating</c> implementation counts among those that a default on the struct may call (rule 4.4.1.2).
    /// </summary>
    [Fact]
    public void DefaultOnAStructWithAMutatingExplicitMember_IsAnError()
        => AssertErrors(
            """
            interface Steps { func Step(); func Twice() { Step(); Step() } }
            struct S(var N: Int) : Steps { override mutating func Steps.Step() { N += 1 } }
            func Main() { var s = S(1); s.Twice(); (s as Steps).Twice() }
            """,
            "SILK2285 3:31: Calling the default 'Steps.Twice' would change a copy of 'S', because its 'Steps.Step' is 'mutating'; convert it to 'Steps' first and use that value, as in 'let s2: Steps = s'\n2:61: 'S.Steps.Step' is declared here");

    /// <summary>
    /// So does an explicit default, which may call other members, and so do both where a default value of the interface uses
    /// them.
    /// </summary>
    [Fact]
    public void ExplicitMembers_CountAmongWhatADefaultOnAStructReaches()
        => AssertErrors(
            """
            interface Top { func Part() { }; func Whole() { Part() }; func Show(n: Int = Count()); func Count(): Int = 1 }
            interface Steps : Top { func Step(): Int; override func Top.Part() { Step() } }
            struct S(var N: Int) : Steps {
                override mutating func Steps.Step(): Int { N += 1; return N }
                override func Show(n: Int) { }
            }
            struct Counts(var N: Int) : Top {
                override mutating func Top.Count(): Int { N += 1; return N }
                override func Show(n: Int) { }
            }
            struct Keeps(var N: Int) : Steps {
                override mutating func Steps.Step(): Int { N += 1; return N }
                override func Top.Part() { }
                override func Show(n: Int) { }
            }
            func Main() {
                S(1).Whole()
                S(1).Show()
                Counts(1).Show()
                Counts(1).Show(1)
                Keeps(1).Whole()
            }
            """,
            "SILK2285 17:10: Calling the default 'Top.Whole' would change a copy of 'S', because its 'Steps.Step' is 'mutating'; convert it to 'Top' first and use that value, as in 'let t: Top = S(1)'\n4:34: 'S.Steps.Step' is declared here",
            "SILK2290 18:10: The default value of 'n' may change a copy of 'S', because 'S.Steps.Step' is 'mutating'; pass an argument for it\n4:34: 'S.Steps.Step' is declared here",
            "SILK2290 19:15: The default value of 'n' may change a copy of 'Counts', because 'Counts.Top.Count' is 'mutating'; pass an argument for it\n8:32: 'Counts.Top.Count' is declared here");

    /// <summary>
    /// A member that implements one again has to fit every member that .NET cannot implement apart from it, and so has the
    /// implementation of a base class.
    /// </summary>
    [Theory]
    [InlineData(
        "class D : C(), I1 { override func F(): Any = 5 }",
        "SILK2126 4:40: 'F' returns 'Any', but 'I1.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n2:35: 'I1.F' is declared here")]
    [InlineData(
        "struct D : I2 { override func F() = Value() }",
        "SILK2126 4:31: 'F' returns 'Any', but 'I1.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n2:35: 'I1.F' is declared here")]
    [InlineData(
        "class D : C(), I1 { override func F(): String = \"\"; override let P: Int = 5 }",
        "SILK2211 4:66: Property 'P' must be declared with 'var' because 'I1.P' has a setter\n2:61: 'I1.P' is declared here")]
    [InlineData("class D : OfRoot(), I1", "SILK2198 4:7: 'D' does not implement 'I1.F(): String' and 'I1.P: Int'")]
    [InlineData("class D : OfRoot(), Default", "SILK2198 4:7: 'D' does not implement 'Default.F(): String' and 'Default.P: Int'")]
    [InlineData("abstract class D : OfRoot(), Default; class E : D()", "SILK2198 4:45: 'E' does not implement 'Default.F(): String' and 'Default.P: Int'")]
    [InlineData("class D : Two(), Join", "SILK2198 4:7: 'D' does not implement 'Join.F(): Any'")]
    [InlineData("class D : OneAndPlain(), Join", "SILK2198 4:7: 'D' does not implement 'Join.F(): Any'")]
    public void MembersThatOverrideOneAnother_AreCheckedTogether(string type, string error)
        => AssertErrors(
            $$"""
            interface I0 { func F(): Any; let P: Int }
            interface I1 : I0 { override func F(): String; override var P: Int }
            open class C : I1 { override func I1.F(): String = ""; override var I1.P: Int = 1 }
            {{type}}
            interface I2 : I1 { override func I1.F(): String = ""; override var I1.P: Int
                get() = 1
                set(v) { } }
            interface Default : I0 { override func F(): String = ""; override var P: Int
                get() = 1
                set(v) { } }
            open class OfRoot : I0 { override func I0.F(): Any = 5; override let I0.P: Int = 1 }
            interface A { func F(): Any }
            interface B { func F(): Any }
            interface Join : A, B { override func F(): Any = "" }
            open class Two : A, B { override func A.F(): Any = 1; override func B.F(): Any = 2 }
            open class OneAndPlain : A, B { override func A.F(): Any = 1; override func F(): Any = 2 }
            func Value(): Any = 1
            func Main() { }
            """,
            error);

    /// <summary>
    /// A type has one implementation of the members that an interface joins, so it must implement them again where its base
    /// classes do so apart, in one class or in several.
    /// </summary>
    [Theory]
    [InlineData("open class C2 : C(), B { override func F() = \"C2\"; override let P = 2 }")]
    [InlineData("open class C2 : C(), B { override func B.F() = \"C2\"; override let B.P = 2 }")]
    [InlineData("open class C1 : C(), B { override func F() = \"C1\"; override let P = 1 }; open class C2 : C1() { override func F() = \"C2\"; override let P = 2 }")]
    [InlineData("open class C0 : B { override func F() = \"C0\"; override let P = 0 }; open class C2 : C0(), A { override func A.F() = \"C2\"; override let A.P = 2 }")]
    [InlineData("open class C2 : Unrelated(), B")]
    [InlineData("open class C2 : Plain(), A, B { override func A.F() = \"C2\"; override let A.P = 2 }")]
    [InlineData("open class C2 : A, B { override func A.F() = \"A\"; override let A.P = 1; override func B.F() = \"B\"; override let B.P = 2 }")]
    public void MembersThatBaseClassesImplementApart_MustBeImplementedAgainWhereTheyAreJoined(string classes)
    {
        foreach (var bodies in new[] { "func F(): String; let P: Int", "func F(): String = \"\"; var P: Int get() = 0" })
        {
            foreach (var joined in new[] { "override func F(): String; override let P: Int", "override func F(): String = \"\"; override var P: Int get() = 0" })
            {
                AssertErrors(
                    $$"""
                    interface A { func F(): String; let P: Int }
                    interface B { {{bodies}} }
                    interface J : A, B { {{joined}} }
                    open class C : A { override func A.F() = "C"; override let A.P = 1 }
                    open class Unrelated : A { override func A.F() = "C"; override let A.P = 1; func F() = "U"; let P = 3 }
                    open class Plain { func F() = "P"; let P = 4 }
                    {{classes}}
                    open class D : C2(), J
                    abstract class Leaves : C2(), J
                    class E : Leaves()
                    class Below : D()
                    class Solved : C2(), J { override func J.F() = "D"; override let J.P = 5 }
                    class SolvedBelow : Leaves(), J { override func A.F() = "E"; override let B.P = 5 }
                    func Main() { }
                    """,
                    "SILK2198 8:12: 'D' does not implement 'J.F(): String' and 'J.P: Int'",
                    "SILK2198 10:7: 'E' does not implement 'J.F(): String' and 'J.P: Int'");
            }
        }
    }

    /// <summary>
    /// What the interfaces have for the members that base classes implement apart does not matter: neither a default nor a type
    /// that fits another interface is in conflict with the interface that joins them.
    /// </summary>
    [Theory]
    [InlineData("open class C2 : C(), B { override func B.F() = \"C2\" }")]
    [InlineData("open class C2 : C(), B { override func F() = \"C2\" }")]
    [InlineData("open class C2 : Default, B { override func A.F() = \"A\"; override func B.F() = \"B\" }")]
    [InlineData("open class C2 : Unrelated(), B")]
    public void DefaultsForMembersThatBaseClassesImplementApart_AreInNoConflict(string classes)
    {
        foreach (var joined in new[] { "func F(): String", "func F() = \"\"" })
        {
            AssertErrors(
                $$"""
                interface A { func F(): String }
                interface B { func F(): String }
                interface Default : A { override func F() = "" }
                interface J : A, B { override {{joined}} }
                interface Other { func F(): Int }
                open class C : Default { override func A.F() = "C" }
                open class Unrelated : Default { override func A.F() = "C"; open func F() = "U" }
                {{classes}}
                class D : C2(), J
                abstract class Leaves : C2(), J
                class E : Leaves(), J { override func F() = "E" }
                abstract class LeavesTwo : C(), B, Other { override func B.F() = "L" }
                abstract class JoinsTwo : LeavesTwo(), J
                class Solved : JoinsTwo(), J, Other { override func J.F() = "S"; override func F() = 5 }
                func Main() { }
                """,
                "SILK2198 9:7: 'D' does not implement 'J.F(): String'");
        }
    }

    /// <summary>
    /// A member that does not fit has nothing to do with the members that base classes implement apart, or with one
    /// implementation for all of them, whether it is new or overrides one of a base class.
    /// </summary>
    [Theory]
    [InlineData("func F(): Int = 5; open let P: Int = 5", "func F(): Int = 6; override let P: Int = 6")]
    [InlineData("func F() = 5; open let P = 5", "func F(): Int = 6; override let P: Int = 6")]
    [InlineData("func F() = 5; open let P = 5", "func F() = 6; override let P = 6")]
    [InlineData("func F(): Int = 5; open let P: Int = 5", "func F() = 6; override let P = 6")]
    public void UnrelatedMember_IsApartFromTheMembersThatBaseClassesImplementApart(string unrelated, string overrides)
        => AssertErrors(
            $$"""
            interface A { func F(): String; let P: String }
            interface B { func F(): String; let P: String }
            interface J : A, B { override func F(): String; override let P: String }
            open class C : A { override func A.F() = "C"; override let A.P = "C"; open {{unrelated}} }
            open class C2 : C(), B { override func B.F() = "C2"; override let B.P = "C2" }
            abstract class Leaves : C2(), J
            abstract class Overrides : Leaves() { override {{overrides}} }
            abstract class Again : Overrides() { override {{overrides}} }
            class Below : Again(), J { override func J.F() = "E"; override let J.P = "E" }
            abstract class OnlyOne : C(), B
            abstract class JoinsOne : OnlyOne(), J
            class OfOne : JoinsOne() { override {{overrides}} }
            open class Apart : A { override func A.F() = "A"; override let A.P = "A" }
            open class ApartToo : Apart(), B { override func B.F() = "B"; override let B.P = "B" }
            abstract class Declares : ApartToo(), J { func F(): Int = 6; let P: Int = 6 }
            abstract class Hides : ApartToo(), J { let F: Int = 6 }
            class BelowHides : Hides(), J { override func J.F() = "H"; override let J.P = "H" }
            class D : C2(), J { override func F(): Int = 6; override let P: Int = 6 }
            func Main() { }
            """,
            "SILK2198 18:7: 'D' does not implement 'J.F(): String' and 'J.P: String'");

    /// <summary>
    /// Below a class that leaves the joined members out, an <c>override</c> of the plain name implements them only where the
    /// class lists the interface again, as for any inherited explicit implementation.
    /// </summary>
    [Theory]
    [InlineData("open class C2 : C(), B { override func F() = \"C2\" }")]
    [InlineData("open class C2 : Unrelated(), B")]
    [InlineData("open class C2 : A, B { override func A.F() = \"A\"; override func F() = \"B\" }")]
    public void OverrideBelowAClassThatLeavesTheJoinedMemberOut_MustListTheInterfaceAgain(string classes)
        => AssertErrors(
            $$"""
            interface A { func F(): String }
            interface B { func F(): String }
            interface J : A, B { override func F(): String }
            open class C : A { override func A.F() = "C" }
            open class Unrelated : A { override func A.F() = "C"; open func F() = "U" }
            {{classes}}
            abstract class Leaves : C2(), J
            class Lists : Leaves(), J { override func F() = "E" }
            class D : Leaves() { override func F() = "E" }
            func Main() { }
            """,
            "SILK2198 9:7: 'D' does not implement 'J.F(): String'; list 'J' to implement it with 'D.F'");

    /// <summary>
    /// The error for the joined members that a class leaves out says which interface to list if members of the class would
    /// implement them then. An <c>override</c> among these has no error of its own, and the class compiles once it lists the
    /// interface.
    /// </summary>
    [Theory]
    [InlineData("class G : L()", "override func F() = \"G\"", "'J.F(): String'; list 'J' to implement it with 'G.F'", "'J.P: Int'")]
    [InlineData("class G : L()", "override func F() = \"G\"; override let P = 3", "'J.F(): String' and 'J.P: Int'; list 'J' to implement them with 'G.F' and 'G.P'")]
    [InlineData("class G(override let P: Int) : L()", "override func F() = \"G\"", "'J.F(): String' and 'J.P: Int'; list 'J' to implement them with 'G.F' and 'G.P'")]
    [InlineData("class G : M()", "override func F() = \"G\"; override let P = 3", "'J.F(): String' and 'J.P: Int'; list 'J' to implement them with 'G.F' and 'G.P'")]
    [InlineData("class G : L2()", "override func F() = \"G\"; override let P = 3", "'J.F(): String', 'J.P: Int', 'J2.F(): String' and 'J2.P: Int'; list 'J' to implement them with 'G.F' and 'G.P'")]
    [InlineData("class G : N()", "override func F() = \"G\"; override let P = 3", "'I.F(): String' and 'I.P: Int'; list 'Outer.I' to implement them with 'G.F' and 'G.P'")]
    public void MembersThatWouldImplementTheJoinedOnes_AreInTheErrorWithTheInterfaceToList(string header, string members, params string[] missing)
    {
        AssertErrors(Joined($"{header} {{ {members} }}"), [.. missing.Select(static members => $"SILK2198 13:7: 'G' does not implement {members}")]);

        var toList = missing[0].Split("; list '")[^1].Split('\'')[0];
        AssertErrors(Joined($"{header}, {toList} {{ {members} }}"), [.. missing.Skip(1).Select(static members => $"SILK2198 13:7: 'G' does not implement {members}")]);
    }

    /// <summary>
    /// A member without <c>override</c> is meant for the interface as well. The class that lists it is told to mark the member.
    /// </summary>
    [Fact]
    public void MemberWithoutOverrideThatWouldImplementTheJoinedOne_IsInTheErrorWithTheInterfaceToList()
    {
        AssertErrors(
            Joined("class G : L() { func F() = \"G\"; override let P = 3 }"),
            "SILK2198 13:7: 'G' does not implement 'J.F(): String' and 'J.P: Int'; list 'J' to implement them with 'G.F' and 'G.P'");
        AssertErrors(
            Joined("class G : L(), J { func F() = \"G\"; override let P = 3 }"),
            "SILK2223 13:25: 'F' must be marked 'override' because it implements 'J.F'\n3:36: 'J.F' is declared here");
    }

    /// <summary>
    /// The error stays as it is if listing the interface would not help: the class declares no such member, or one that does not
    /// fit all that it would have to implement. Then an <c>override</c> has its own error.
    /// </summary>
    [Theory]
    [InlineData("class G : L()", "SILK2198 13:7: 'G' does not implement 'J.F(): String' and 'J.P: Int'")]
    [InlineData("class G : M()", "SILK2198 13:7: 'G' does not implement 'J.F(): String' and 'J.P: Int'")]
    [InlineData("class G : L(), J", "SILK2198 13:7: 'G' does not implement 'J.F(): String' and 'J.P: Int'")]
    [InlineData("class G : L() { protected func F() = \"G\"; func P() = 3 }", "SILK2198 13:7: 'G' does not implement 'J.F(): String' and 'J.P: Int'")]
    [InlineData("class G : L() { func F() = 5; func F(n: Int) = \"G\"; let P = \"G\" }", "SILK2198 13:7: 'G' does not implement 'J.F(): String' and 'J.P: Int'")]
    [InlineData(
        "class G : L() { override func F() = 5; let P = 3 }",
        "SILK2198 13:7: 'G' does not implement 'J.P: Int'; list 'J' to implement it with 'G.P'",
        "SILK2319 13:31: 'F' overrides nothing; 'C2' implements 'B.F' explicitly\n6:42: 'C2.B.F' is declared here")]
    [InlineData(
        "abstract class G : L() { override func F() = \"G\" }",
        "SILK2319 13:40: 'F' overrides nothing; 'C2' implements 'B.F' explicitly\n6:42: 'C2.B.F' is declared here")]
    public void MembersThatWouldNotImplementTheJoinedOnes_AreNotInTheError(string type, params string[] errors)
        => AssertErrors(Joined(type), errors);

    /// <summary>
    /// An implementation that the class names explicitly, for an interface that it does not list, has an error with the same
    /// advice, and another member of the class would not implement the member then.
    /// </summary>
    [Fact]
    public void MemberBesideAnExplicitImplementationForAnUnlistedInterface_IsNotInTheError()
        => AssertErrors(
            Joined("class G : L() { override func J.F() = \"J\"; override func F() = \"G\"; override let P = 3 }"),
            "SILK2198 13:7: 'G' does not implement 'J.P: Int'; list 'J' to implement it with 'G.P'",
            "SILK2311 13:31: 'G' does not list 'J', so it cannot implement 'J.F'");

    /// <summary>
    /// The advice does not depend on the other members of the name that a base class has, for which an <c>override</c> would have
    /// another error. What the class leaves out as well is not reported before the name is right.
    /// </summary>
    [Theory]
    [InlineData(
        "class G : L() { override func F() = \"G\" }",
        "SILK2198 7:7: 'G' does not implement 'J.F(): String'; list 'J' to implement it with 'G.F'")]
    [InlineData(
        "class G : L() { override func F() = \"G\"; override func F(n: Int) = \"G\" }",
        "SILK2198 7:7: 'G' does not implement 'J.F(): String' and 'J.F(Int): String'; list 'J' to implement them with 'G.F'")]
    [InlineData(
        "class G : L() { func F() = \"G\"; override func F(n: String) = \"G\"; func F(n: Int) = \"G\" }",
        "SILK2319 7:47: 'F' overrides nothing; 'C2' implements 'B.F' explicitly\n5:42: 'C2.B.F' is declared here")]
    [InlineData(
        "abstract class M : L() { func F(n: String) = \"M\"; private func F(n: Int) = \"M\" }; class G : M() { override func F() = \"G\"; override func F(n: Int) = \"G\" }",
        "SILK2198 7:89: 'G' does not implement 'J.F(): String' and 'J.F(Int): String'; list 'J' to implement them with 'G.F'")]
    [InlineData(
        "abstract class M : L() { private func F() = \"M\" }; class G : M() { override func F() = \"G\"; func F(n: Int) = \"G\" }",
        "SILK2198 7:58: 'G' does not implement 'J.F(): String'; list 'J' to implement it with 'G.F'")]
    public void OverloadsOfAMemberThatWouldImplementTheJoinedOne_DoNotMatter(string type, params string[] errors)
        => AssertErrors(
            $$"""
            interface A { func F(): String; func F(n: Int): String }
            interface B { func F(): String; func F(n: Int): String }
            interface J : A, B { override func F(): String; override func F(n: Int): String }
            open class C : A { override func A.F() = "a"; override func A.F(n: Int) = "a" }
            open class C2 : C(), B { override func B.F() = "b"; override func B.F(n: Int) = "b" }
            abstract class L : C2(), J
            {{type}}
            func Main() { }
            """,
            errors);

    /// <summary>
    /// Of two missing members of one name and different kinds, the one that a member would implement is reported first.
    /// </summary>
    [Theory]
    [InlineData("override func F() = \"G\"", "'J.F(): String'; list 'J' to implement it with 'G.F'")]
    [InlineData("override let F = 3", "'K.F: Int'; list 'K' to implement it with 'G.F'")]
    public void MissingMemberOfTheOtherKind_IsNotInTheError(string member, string missing)
        => AssertErrors(
            $$"""
            interface A { func F(): String }
            interface B { func F(): String }
            interface J : A, B { override func F(): String }
            interface P { let F: Int }
            interface Q { let F: Int }
            interface K : P, Q { override let F: Int }
            open class C : A, B, P, Q { override func A.F() = "A"; override func B.F() = "B"; override let P.F = 1; override let Q.F = 2 }
            abstract class L : C(), J, K
            class G : L() { {{member}} }
            func Main() { }
            """,
            $"SILK2198 9:7: 'G' does not implement {missing}");

    private static string Joined(string type)
        => $$"""
            interface A { func F(): String; let P: Int }
            interface B { func F(): String; let P: Int }
            interface J : A, B { override func F(): String; override let P: Int }
            interface J2 : A, B { override func F(): String; override let P: Int }
            open class C : A { override func A.F() = "a"; override let A.P = 1 }
            open class C2 : C(), B { override func B.F() = "b"; override let B.P = 2 }
            abstract class L : C2(), J
            abstract class M : L() { open func F() = "M"; open let P = 5 }
            abstract class L2 : C2(), J, J2
            class Outer { interface I : A, B { override func F(): String; override let P: Int } }
            abstract class N : C2(), Outer.I
            func Main() { }
            {{type}}
            """;

    /// <summary>
    /// A missing <c>override</c> is the only error, in the class that joins the members and in one below it.
    /// </summary>
    [Fact]
    public void MissingOverrideOfTheJoinedMember_IsReportedOnce()
        => AssertErrors(
            """
            interface A { func F(): String }
            interface B { func F(): String }
            interface J : A, B { override func F(): String }
            open class C : A { override func A.F() = "a" }
            open class C2 : C(), B { override func B.F() = "b" }
            abstract class L : C2(), J { func F() = "L" }
            class D : L()
            class E : C2(), J { func F() = "E" }
            func Main() { }
            """,
            "SILK2223 6:35: 'F' must be marked 'override' because it implements 'J.F'\n3:36: 'J.F' is declared here",
            "SILK2223 8:26: 'F' must be marked 'override' because it implements 'J.F'\n3:36: 'J.F' is declared here");

    /// <summary>
    /// An <c>override</c> that does not fit the member of its base class is only reported for that, not for the joined member that
    /// it may be meant to implement, whether the type of the one that it overrides is written or inferred.
    /// </summary>
    [Theory]
    [InlineData("(): String")]
    [InlineData("()")]
    public void OverrideThatDoesNotFit_IsNotReportedForTheJoinedMemberToo(string signature)
        => AssertErrors(
            $$"""
            interface A { func F(): String }
            interface B { func F(): String }
            interface J : A, B { override func F(): String }
            open class C : A { override func A.F() = "C"; open func F{{signature}} = "own" }
            open class C2 : C(), B
            abstract class Leaves : C2(), J
            class D : Leaves(), J { override func F(): Int = 6 }
            func Main() { }
            """,
            "SILK2126 7:44: 'F' returns 'Int', but 'C.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n4:57: 'C.F' is declared here");

    /// <summary>
    /// The implementation of a base class is for all joined members if the others have none, or only a default.
    /// </summary>
    [Theory]
    [InlineData("class D : C(), J")]
    [InlineData("class D : C2(), J")]
    [InlineData("class D : Replaces(), J")]
    [InlineData("class D : Again(), J")]
    [InlineData("class D : Unrelated(), J")]
    [InlineData("class D : BesideDefault(), J")]
    public void OneImplementationInTheBaseClasses_IsForAllJoinedMembers(string type)
        => AssertErrors(
            $$"""
            interface A { func F(): String }
            interface B { func F(): String = "B" }
            interface J : A, B { override func F(): String }
            open class C : A { override func A.F() = "C" }
            open class C2 : C(), B
            open class C3 : A { override func F() = "C3" }
            open class Replaces : C3(), B { override func F() = "R" }
            open class Again : C(), A, B { override func F() = "Again" }
            open class Unrelated : A { override func A.F() = "C"; func F() = 5 }
            interface I : A { override func A.F() = "I" }
            open class HasDefault : I
            open class NoOverride : HasDefault() { func F() = "N" }
            open class BesideDefault : NoOverride(), B { override func B.F() = "B" }
            {{type}}
            func Main() { }
            """);

    /// <summary>
    /// What a .NET base class has for its own interface is a second implementation only beside a public member of it that
    /// implements a joined member as well.
    /// </summary>
    [Theory]
    [InlineData("open class C : OpenWorker()", "'D' does not implement 'J.Work(Int): String'")]
    [InlineData("open class C : OpenWorker(), B", "'D' does not implement 'J.Work(Int): String'")]
    [InlineData("open class C : OpenWorker(), B { override func Work(hours: Nope): String = \"C\" }", "The type 'Nope' could not be found")]
    [InlineData("open class C : OpenWorker(), B { override func Work(hours: Int) = \"C\" }")]
    [InlineData("open class C : OpenWorker(), B { override func B.Work(hours: Int) = \"C\" }")]
    public void DotNetBaseClass_CanImplementJoinedMembersApart(string baseClass, params string[] errors)
    {
        var (program, _) = Bind(
            $$"""
            interface B { func Work(hours: Int): String }
            interface J : IWorker, B { override func Work(hours: Int): String }
            {{baseClass}}
            class D : C(), J
            func Main() { }
            """,
            TestReferences.LoadCore(TestReferences.WithLibrary));
        Assert.Equal(errors, program.Diagnostics.Select(static diagnostic => diagnostic.Message));
    }

    /// <summary>
    /// A default that overrides the member which a base class implements explicitly is no member of the subclass either.
    /// </summary>
    [Fact]
    public void DefaultForAMemberThatABaseClassImplementsExplicitly_IsNoMemberOfTheSubclass()
        => AssertErrors(
            """
            interface A { func F(): String }
            interface B : A { override func F(): String = "B" }
            open class C : A { override func A.F(): String = "C" }
            class D : C(), B
            func Main() { D().F() }
            """,
            "SILK2315 5:19: 'C' implements 'A.F' only for 'A'; use it on '(D() as A)'\n3:36: 'C.A.F' is declared here");

    /// <summary>
    /// <c>override</c> is missing only if the type fits, which is known once it is inferred. An <c>override</c> without a
    /// written type implements what may fit, and its type is checked then. The default values come only with a member that is
    /// implemented.
    /// </summary>
    [Fact]
    public void InferredTypeOfAMemberThatMayImplementOneAgain_DecidesWhatIsReported()
        => AssertErrors(
            """
            interface A { func F(n: Int = 1): String; let P: String }
            interface B { func F(n: Int): Int }
            open class C : A { override func A.F(n: Int) = "C"; override let A.P = "C" }
            class Fits : C(), A { func F(n: Int) = "x"; let P = "x" }
            class Other : C(), A { func F(n: Int) = 5; let P = 5 }
            class ForB : C(), A, B { override func F(n: Int) = 5; func G() = F() }
            class Wrong : C(), A { override func F(n: Int) = 5; override let P = 5 }
            interface I : A { override func A.F(n: Int) = "I" }
            interface J : I { func F(n: Int) = "J" }
            interface K : I { override func F(n: Int) = 5 }
            interface L { func F(n: Int = 3): Int }
            class Both : C(), A, L { override func F(n: Int) = 5; func G() = F() }
            interface M { func G() = "M" }
            interface N : M { override func M.G() = "N" }
            interface O { func G() = 5 }
            struct P : N, O { override func G() = 5 }
            struct Q : N, O { override func G(): Int = 5 }
            class R : N, O { func G(): Int = 5 }
            class S : N { func G(): Int = 5 }
            interface T { func F(n: Int): String }
            class U : C(), A, T { func F(n: Int): String = "x" }
            func Main() { Other().F() }
            """,
            "SILK2223 4:28: 'F' must be marked 'override' because it implements 'A.F'\n1:20: 'A.F' is declared here",
            "SILK2223 4:49: 'P' must be marked 'override' because it implements 'A.P'\n1:47: 'A.P' is declared here",
            "SILK2050 6:68: No argument for parameter 'n' of 'ForB.F'",
            "SILK2126 7:38: 'F' returns 'Int', but 'A.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n1:20: 'A.F' is declared here",
            "SILK2126 7:66: 'P' returns 'Int', but 'A.P' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n1:47: 'A.P' is declared here",
            "SILK2122 9:24: 'F' must be marked 'override' because it overrides 'A.F'\n1:20: 'A.F' is declared here",
            "SILK2126 10:33: 'F' returns 'Int', but 'A.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n1:20: 'A.F' is declared here",
            "SILK2126 16:33: 'G' returns 'Int', but 'M.G' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n13:20: 'M.G' is declared here",
            "SILK2126 17:38: 'G' returns 'Int', but 'M.G' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n13:20: 'M.G' is declared here",
            "SILK2223 18:23: 'G' must be marked 'override' because it implements 'O.G'\n15:20: 'O.G' is declared here",
            "SILK2223 21:28: 'F' must be marked 'override' because it implements 'T.F'\n20:20: 'T.F' is declared here",
            "SILK2050 22:25: No argument for parameter 'n' of 'Other.F'");

    /// <summary>
    /// A call on <c>super</c> that leaves out an argument is not reported too, if the member of the base class would have the
    /// default value once the reported error is corrected: a missing <c>override</c>, a type that does not fit, or one that is not
    /// <c>public</c>.
    /// </summary>
    [Theory]
    [InlineData(
        "open class P : J { open func F(n: Int) = \"P\" }\nclass D : P(), J { override func F(n: Int) = \"D\" + super.F() }",
        "SILK2223 3:30: 'F' must be marked 'override' instead of 'open' because it implements 'I.F'\n1:20: 'I.F' is declared here")]
    [InlineData(
        "open class P : X(), I { func F(n: Int) = \"P\" }\nclass D : P(), I { override func F(n: Int) = \"D\" + super.F() }",
        "SILK2122 3:30: 'F' must be marked 'override' because it overrides 'X.F'\n5:63: 'X.F' is declared here")]
    [InlineData(
        "open class P : X(), I { override func F(n: Int): Any = \"P\" }\nclass D : P(), I { override func F(n: Int) = \"D\" + super.F() }",
        "SILK2126 3:50: 'F' returns 'Any', but 'X.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n5:63: 'X.F' is declared here")]
    [InlineData(
        "open class P { open func F(n: Int): Any = \"P\" }\nclass D : P(), I { func T() = super.F() }",
        "SILK2198 4:7: 'D' does not implement 'I.F(Int): String'")]
    [InlineData(
        "open class P { protected open func F(n: Int) = \"P\" }\nclass D : P(), I { override func F(n: Int) = \"D\" + super.F() }",
        "SILK2340 4:34: 'D.F' cannot implement 'I.F' because it is protected; implement it explicitly, as 'override func I.F'")]
    public void DefaultValueOnSuper_IsNotMissedBelowAnotherError(string classes, string error)
        => AssertErrors(
            $$"""
            interface I { func F(n: Int = 1): String }
            interface J : I { override func I.F(n: Int) = "J" }
            {{classes}}
            open class X : I { override func I.F(n: Int) = "I"; open func F(n: Int) = "X" }
            func Main() { }
            """,
            error);

    /// <summary>
    /// So it is where the type of the member that lacks <c>override</c> is not known yet when the call is bound.
    /// </summary>
    [Fact]
    public void DefaultValueOnSuper_IsNotMissedBelowAnInferredMemberWithoutOverride()
        => AssertErrors(
            """
            interface I { func F(n: Int = 3) = M().G() }
            open class P : I { override func I.F(n: Int) = "P" }
            open class M : P(), I { func G() = "${D().T()}"; open func F(n: Int) = Make(n) }
            class D : M(), I { override func F(n: Int): String = "D"; func T() = super.F() }
            func Make(n: Int) = "$n"
            func Main() { }
            """,
            "SILK2223 3:60: 'F' must be marked 'override' instead of 'open' because it implements 'I.F'\n1:20: 'I.F' is declared here");

    /// <summary>
    /// A broken member of an abstract class may be meant to implement the interface method, instead of the one that does not fit.
    /// </summary>
    [Fact]
    public void DefaultValueOnAnAbstractClass_IsNotMissedBesideABrokenMember()
        => AssertErrors(
            """
            interface I { func F(n: Int = 3): String }
            open class X { open func F(n: Int): Any = n }
            abstract class C : X(), I { override func F(n: Unknown): String = "C"; func G(): Any = self.F() }
            func Main() { }
            """,
            "SILK2014 3:48: The type 'Unknown' could not be found");

    /// <summary>
    /// A class is reported if the member that it inherits cannot implement an interface method. What a call of that name means is
    /// not known until the class is corrected, so its result is not reported.
    /// </summary>
    [Theory]
    [InlineData("func T(): Int = super.F()")]
    [InlineData("func T(): Int = self.F(); func U(): String = self.F()")]
    [InlineData("func T(): Int = F(); func U(): String = F()")]
    [InlineData("func T(): Int = 1", "D().F()")]
    public void CallOnAClassWhoseMemberDoesNotFitTheInterface_IsNotReported(string members, string call = "D().T()")
    {
        const string Error = "SILK2198 4:7: 'D' does not implement 'B.F(Int): String'";
        const string NotPublic = "SILK2340 4:16: 'X.F(Int)' cannot implement 'B.F(Int)' because it is protected; implement it explicitly, as 'override func B.F'\n3:42: 'X.F' is declared here";
        AssertErrors(ProgramWith("open func F(n: Int): Any = n"), Error);
        AssertErrors(ProgramWith("open func F(n: Int) = Make(n)"), Error);
        AssertErrors(ProgramWith("protected open func F(n: Int) = \"X$n\""), NotPublic);

        string ProgramWith(string member) => $$"""
            interface B { func F(n: Int = 8): String }
            open class V { func F(): Int = 1 }
            open class X : V() { {{member}} }
            class D : X(), B { {{members}} }
            func Make(n: Int): Any = n
            func Main() { let i: Int = {{call}}; let s: String = {{(call == "D().T()" ? "\"\"" : call)}} }
            """;
    }

    /// <summary>
    /// A call on <c>super</c> can depend on an error of the base class or of the type itself.
    /// </summary>
    [Theory]
    [InlineData("open func F(n: Int): Any = n", "open class P : X(), B\nclass D : P() { func T(): Int = super.F(); func U(): String = self.F() }", "SILK2198 4:12: 'P' does not implement 'B.F(Int): String'")]
    [InlineData("open func F(n: Int): Any = n", "open class P : X(), B\nclass D : P() { override func F(n: Int): String = \"D\"; func T(): Int = super.F() }", "SILK2198 4:12: 'P' does not implement 'B.F(Int): String'")]
    [InlineData("open func F(n: Int): Any = n", "open class P : X(), B\nclass D : P(), B { override func B.F(n: Int) = \"D\"; func T(): Int = super.F() }", "SILK2198 4:12: 'P' does not implement 'B.F(Int): String'")]
    [InlineData("open func F(n: Int): Any = n", "abstract class P : X(), B\nclass D : P() { func T(): String = super.F() }", "SILK2198 5:7: 'D' does not implement 'B.F(Int): String'")]
    [InlineData(
        "protected open func F(n: Int) = \"X$n\"",
        "abstract class P : X(), B\nclass D : P() { func T(): Int = super.F() }",
        "SILK2340 5:7: 'X.F(Int)' cannot implement 'B.F(Int)' because it is protected; list 'B' and implement it explicitly, as 'override func B.F'\n3:42: 'X.F' is declared here")]
    public void CallOnSuperOfAClassWhoseMemberDoesNotFitTheInterface_IsNotReported(string member, string classes, string error)
        => AssertErrors(
            $$"""
            interface B { func F(n: Int = 8): String }
            open class V { func F(): Int = 1 }
            open class X : V() { {{member}} }
            {{classes}}
            func Main() { }
            """,
            error);

    /// <summary>
    /// The type of a member that is not <c>public</c> does not matter, so it is not reported either where a type is not known yet.
    /// </summary>
    [Fact]
    public void CallOnAClassWhoseMemberIsNotPublic_IsNotReportedBeforeTheTypesAreKnown()
        => AssertErrors(
            """
            class D : X(), B { func Q() = super.F(); func R(): Int = Q() }
            open class V { func F(): Int = 1 }
            open class X : V() { protected open func F(n: Int): String = "X$n" }
            interface B { func F(n: Int = 8) = "B$n" }
            func Main() { }
            """,
            "SILK2340 1:16: 'X.F(Int)' cannot implement 'B.F(Int)' because it is protected; implement it explicitly, as 'override func B.F'\n3:42: 'X.F' is declared here");

    /// <summary>
    /// A missing argument is not reported if it turns out only after the call was bound that the member does not fit.
    /// </summary>
    [Fact]
    public void DefaultValueOnSuper_IsNotMissedForAnInferredMemberThatDoesNotFit()
        => AssertErrors(
            """
            interface I { func F(n: Int = 3) = "I${D().T()}" }
            open class M { open func F(n: Int): Any = n }
            class D : M(), I { func T() = super.F() }
            func Main() { }
            """,
            "SILK2198 3:7: 'D' does not implement 'I.F(Int): String'");

    /// <summary>
    /// Errors in the arguments are still reported, and so are those of calls that another name or type decides.
    /// </summary>
    [Fact]
    public void CallBesideAMemberThatDoesNotFitTheInterface_IsStillReported()
        => AssertErrors(
            """
            interface B { func F(n: Int = 8): String; func G(n: Int = 8): String }
            open class X { open func F(n: Int): Any = n; open func G(n: Int) = "X$n" }
            class D : X(), B { func T(): Int = self.F(Missing()); func U(): Int = super.G() }
            func OnBase(x: X): Int = x.F()
            func OnInterface(b: B): Int = b.F()
            func Main() { }
            """,
            "SILK2198 3:7: 'D' does not implement 'B.F(Int): String'",
            "SILK2002 3:43: The function 'Missing' does not exist",
            "SILK2009 3:71: Cannot convert type 'String' to 'Int'",
            "SILK2050 4:30: No argument for parameter 'n' of 'X.F'",
            "SILK2009 5:31: Cannot convert type 'String' to 'Int'");

    /// <summary>
    /// Without a written type, the member has the type of the one that it names, also where another interface narrows that.
    /// </summary>
    [Fact]
    public void MemberWithoutAType_MustFitTheOnesThatNarrowTheOneItNames()
        => AssertErrors(
            """
            open class X { }
            class Y : X()
            interface A { func F(): X; func G() = X(); let P: X }
            interface B : A { override func F(): Y; override func G(): Y; override let P: Y }
            class C : B { override func A.F() = Y(); override func A.G() = Y(); override let A.P = Y() }
            class D : B { override func B.F() = Y(); override func A.G(): Y = Y(); override let B.P = Y() }
            func Main() { }
            """,
            "SILK2126 5:31: 'F' returns 'X', but 'B.F' returns 'Y'; an override returns the same type or a reference type that is a subtype of it\n4:33: 'B.F' is declared here",
            "SILK2126 5:58: 'G' returns 'X', but 'B.G' returns 'Y'; an override returns the same type or a reference type that is a subtype of it\n4:55: 'B.G' is declared here",
            "SILK2126 5:84: 'P' returns 'X', but 'B.P' returns 'Y'; an override returns the same type or a reference type that is a subtype of it\n4:76: 'B.P' is declared here");

    /// <summary>
    /// The default of an interface can use a member of a class that would implement it, before it is known whether that does.
    /// </summary>
    [Fact]
    public void DefaultWhoseTypeComesFromAnImplementation_IsCompared()
        => AssertErrors(
            """
            interface A { func F() = Z().F(); var P: Any get() = Z().P }
            interface B : A { override func A.F() = "b"; override var A.P: Any get() = "b" }
            class Z : B { func F() = "z"; let P = Z().F() }
            open class C : D { override func D.F() = "c" }
            interface D { func F() = Y().F() }
            class Y : C(), D { func F() = "y" }
            interface E { func F() = X().F() }
            interface G : E { override func E.F() = "g" }
            class X : G { override func F() = "x" }
            interface H { func F() = W().F() }
            interface I : H { override func H.F() = 5 }
            class W : I { func F() = "w" }
            func Main() { }
            """,
            "SILK2223 3:20: 'F' must be marked 'override' because it implements 'A.F'\n1:20: 'A.F' is declared here",
            "SILK2223 6:25: 'F' must be marked 'override' because it implements 'D.F'\n5:20: 'D.F' is declared here",
            "SILK2009 11:41: Cannot convert type 'Int' to 'String'\n11:41: use a template to convert it, as in '\"${5}\"'",
            "SILK2223 12:20: 'F' must be marked 'override' because it implements 'H.F'\n10:20: 'H.F' is declared here");

    /// <summary>
    /// A member that joins two others, one of them explicit, does so whether its type is written or not, so both kinds are
    /// reported alike further down.
    /// </summary>
    [Theory]
    [InlineData(": String")]
    [InlineData("")]
    public void OverrideThatJoinsAnExplicitMember_IsKnownFurtherDown(string type)
        => AssertErrors(
            $$"""
            interface A { func F(): String }
            interface A2 : A { override func A.F(): String = "A2" }
            interface B { func F(): String }
            interface J : A2, B { override func F(){{type}} = "J" }
            class C : J { override func A.F(): String = "1"; override func B.F(): String = "2" }
            class D : J { override func A.F(): String = "x"; func F(): String = "plain" }
            class E : J
            func Main() { }
            """,
            "SILK2320 5:66: 'C' already implements 'A.F' explicitly\n5:31: 'C.A.F' is declared here");

    /// <summary>
    /// What has been reported about a type, an interface or an accessor is not reported again for the explicit member.
    /// </summary>
    [Fact]
    public void ErrorThatExplainsTheMember_IsReportedAlone()
        => AssertErrors(
            """
            interface A { func F(n: Unknown); func F(); func Failed<T>(); let P: Int }
            class C : A { override func A.F(n: Int) { }; override func A.F() { }; override func A.Failed(n: Int) { }; override let A.P: Int = 1 }
            class D : A { override func A.F(n: Unknown) { }; override func A.F(n: Unknown) { }; override func A.F() { }; override let A.P: Int = 1 }
            class E : Foo() { override func A.F() { } }
            func Main() { }
            """,
            "SILK2014 1:25: The type 'Unknown' could not be found",
            "SILK2015 1:56: A generic method is not yet supported by the compiler",
            "SILK2014 3:36: The type 'Unknown' could not be found",
            "SILK2014 3:71: The type 'Unknown' could not be found",
            "SILK2014 4:11: The type 'Foo' could not be found");

    /// <summary>
    /// While a type is not known, nothing says that the member would implement one again.
    /// </summary>
    [Fact]
    public void MemberWhoseTypeHasAnError_IsNotMissingOverride()
        => AssertErrors(
            """
            interface A { func F(): String; let P: String }
            open class C : A { override func A.F() = "c"; override let A.P = "c" }
            class D : C(), A { func F(): Unknown = 5; let P: Unknown = 5 }
            class E : C(), A { func F() = Missing(); let P = Missing() }
            interface I : A { override func A.F() = "i" }
            interface J : I { func F(): Unknown }
            class G : C(), A { func F() = H().F() }
            class H { func F() = G().F() }
            interface Z { func F(): Unknown }
            open class OfZ : Z { override func Z.F() = 5 }
            class K : OfZ(), Z { func F(): Int = 5 }
            func Main() { }
            """,
            "SILK2014 3:30: The type 'Unknown' could not be found",
            "SILK2014 3:50: The type 'Unknown' could not be found",
            "SILK2002 4:31: The function 'Missing' does not exist",
            "SILK2002 4:50: The function 'Missing' does not exist",
            "SILK2014 6:29: The type 'Unknown' could not be found",
            "SILK2028 7:25: The return type of 'G.F' cannot be inferred because its body depends on it; add a return type annotation\n7:31: 'G.F' calls 'H.F' here",
            "SILK2028 8:16: The return type of 'H.F' cannot be inferred because its body depends on it; add a return type annotation\n8:22: 'H.F' calls 'G.F' here",
            "SILK2014 9:25: The type 'Unknown' could not be found");

    /// <summary>
    /// A class that inherits an explicit implementation is not reported for an override in an interface that has an error.
    /// </summary>
    [Fact]
    public void ErrorInAnInterface_IsNotReportedAgainForTheInheritedImplementation()
        => AssertErrors(
            """
            interface A { func F(): Any; func G(): String }
            interface Wrong : A { override func G(): Int = 5 }
            interface One : A { override func F(): String = "1" }
            interface Two : A { override func F(): String = "2" }
            interface Both : One, Two
            open class C : A { override func A.F() = "c"; override func A.G() = "c" }
            class D : C(), Wrong
            class E : C(), Both
            func Main() { }
            """,
            "SILK2126 2:42: 'G' returns 'Int', but 'A.G' returns 'String'; an override returns the same type or a reference type that is a subtype of it\n1:35: 'A.G' is declared here",
            "SILK2267 5:23: 'Both' inherits 'F' from both 'One' and 'Two'; override it to choose one\n3:35: 'One.F' is declared here\n4:35: 'Two.F' is declared here");

    /// <summary>
    /// An accessor with an error may be the setter that the property of the interface has.
    /// </summary>
    [Fact]
    public void SetterForAPropertyWithABrokenAccessor_IsNotReported()
        => AssertSyntaxErrors(1, "interface A {\nlet P: Int\n    [X] set(v)\n}\nclass C : A { override var A.P: Int = 1 }\nfunc Main() { }");

    [Theory]
    [InlineData("override let A.P: Int = 1\n    static get() = 1")]
    [InlineData("override var A.P: Int = 1\n    [X] set(v)")]
    [InlineData("override let A.P, A.Q: Int = 1")]
    [InlineData("override let A.P = 1, A.Q = F(1, 2)")]
    public void BrokenAccessorsAndLists_AreReportedAlone(string member)
        => AssertSyntaxErrors(1, $"interface A {{ let P: Int }}\ninterface B {{ let Q: Int }}\nclass C : A{(member.Contains("A.Q", StringComparison.Ordinal) ? ", B" : "")} {{\n{member}\n}}\nfunc Main() {{ }}");

    /// <summary>
    /// An interface settles two explicit defaults with one of its own.
    /// </summary>
    [Fact]
    public void ExplicitDefaultOfAnInterface_SettlesTwoOthers()
        => AssertNoDiagnostics(
            """
            interface T { func F() }
            interface L : T { override func T.F() { } }
            interface R : T { override func T.F() { } }
            interface B : L, R { override func T.F() { } }
            class C : B
            func Main() { (C() as T).F() }
            """);

    /// <summary>
    /// A message names the interface as the declaration does. Of a method and a property of one name, a call means the method.
    /// </summary>
    [Fact]
    public void Messages_NameTheInterfaceAsWritten()
        => AssertErrors(
            """
            open class X { interface I { let V: Int; func W() } }
            open class Y { interface I { let V: Int; let W: Int } }
            struct S : X.I, Y.I {
                override let X.I.V: Int = 1
                override let Y . I.V: Int = 2
                override func X.I.W() { }
                override let Y.I.W: Int = 1
                func T() { W(); W }
            }
            class Lists : X.I { override let Y.I.W: Int = 1; override let V: Int = 1; override func W() { } }
            func Main() { S().W(); S().W }
            """,
            "SILK2315 8:16: 'S' implements 'X.I.W' only for 'X.I'; use it on '(self as X.I)'\n6:23: 'S.X.I.W' is declared here",
            "SILK2315 8:21: 'S' implements 'Y.I.W' only for 'Y.I'; use it on '(self as Y.I)'\n7:22: 'S.Y.I.W' is declared here",
            "SILK2311 10:34: 'Lists' does not list 'Y.I', so it cannot implement 'Y.I.W'",
            "SILK2315 11:19: 'S' implements 'X.I.W' only for 'X.I'; use it on '(S() as X.I)'\n6:23: 'S.X.I.W' is declared here",
            "SILK2315 11:28: 'S' implements 'Y.I.W' only for 'Y.I'; use it on '(S() as Y.I)'\n7:22: 'S.Y.I.W' is declared here");

    [Fact]
    public void MemberWithoutAType_HasTheOneOfTheInterface()
        => AssertErrors(
            """
            interface A { func F(): Int; func G(): Any; let P: Int }
            class C : A {
                override func A.F() = G()
                override func A.G() = "text"
                func G() = (self as A).F()
                override let A.P = Q()
            }
            func Q() = "text"
            func Main() { }
            """,
            "SILK2009 6:24: Cannot convert type 'String' to 'Int'");
}
