using Silk.Testing;
using static Silk.Integration.Tests.LibraryDefaultTests;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Explicit implementations in an interface beside a member of a base class with the same name and parameters (rule 4.11). Unlike
/// a plain default, they are no members of the class, so a member that does not fit the interface member is unrelated.
/// </summary>
public sealed class ExplicitDefaultTests
{
    private const string Interfaces = """
        public interface B { func Work(hours: Int): String; var P: Int }
        public interface J : B { override func B.Work(hours: Int) = "J"; override var B.P: Int get() = 1 set(value) { Print("J set") } }
        """;

    /// <summary>
    /// The explicit default runs for its interface, and the member of the base class on the type, wherever the two come together.
    /// The type of that member can be written or inferred. An open getter is one that .NET would take for that of the interface.
    /// </summary>
    [Theory]
    [InlineData("", "class D : X(), J")]
    [InlineData("", "class D : X(), J, B")]
    [InlineData("public open class C : X(), J", "class D : C()")]
    [InlineData("public open class C : X(), J", "class D : C(), J")]
    [InlineData("public open class C : X()", "class D : C(), J")]
    [InlineData("public abstract class C : X(), J", "class D : C()")]
    [InlineData("public abstract class C : X(), J", "class D : C(), B")]
    [InlineData("", "abstract class C : X(), B; class D : C(), J")]
    public async Task UnrelatedMemberOfABaseClass_LeavesTheExplicitDefault(string baseClass, string program)
    {
        foreach (var x in (string[])["func Work(hours: Int) = 5; let P = 6", "open func Work(hours: Int): Int = 5; open let P: Int = 6"])
        {
            await AssertRunsWithLibraryAsync(
                $"{Interfaces}\npublic open class X {{ {x} }}\n{baseClass}",
                $$"""
                {{program}}
                func Main() {
                    let d = D()
                    (d as B).P = 9
                    Print("${(d as B).Work(1)} ${(d as B).P} ${d.Work(1)} ${d.P}")
                }
                """,
                "J set\nJ 1 5 6\n");
        }
    }

    /// <summary>
    /// The same goes for a public method of a C# class. What that class implements for its own interface still comes first.
    /// </summary>
    [Fact]
    public Task UnrelatedMethodOfADotNetClass_LeavesTheExplicitDefault() => AssertRunsWithLibraryAsync(
        """
        public interface B { func Work(hours: Int): String }
        public interface J : B { override func B.Work(hours: Int) = "J" }
        public interface W : IWorker { override func IWorker.Work(hours: Int) = "W" }
        public open class C : OddWorker()
        """,
        """
        class D : OddWorker(), J
        class E : C(), J, W
        func Main() {
            Print("${(D() as B).Work(1)} ${D().Work(2)} ${(D() as IWorker).Work(3)}")
            Print("${(E() as B).Work(1)} ${E().Work(2)} ${(E() as IWorker).Work(3)}")
        }
        """,
        "J 2 explicit 3\nJ 2 explicit 3\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// A member that is not <c>public</c> cannot implement one of an interface, and neither can the generated <c>Copy</c> of a
    /// struct that returns another type.
    /// </summary>
    [Fact]
    public Task MemberThatCannotImplement_IsUnrelated() => AssertRunsWithLibraryAsync(
        """
        public interface B { func F(): String; let P: Int }
        public interface J : B { override func B.F() = "J"; override var B.P: Int get() = 7 }
        public open class X { protected open func F(): String = "X"; protected open let P: Int = 1 }
        public interface Copying { func Copy(x: Int): String }
        public interface Copied : Copying { override func Copying.Copy(x: Int) = "copied" }
        """,
        """
        class D : X(), J { func Show() = "${F()} $P" }
        struct S(let x: Int) : Copied
        func Main() {
            Print("${(D() as B).F()} ${(D() as B).P} ${D().Show()}")
            Print("${(S(1) as Copying).Copy(2)} ${S(1).Copy(2).x}")
        }
        """,
        "J 7 X 1\ncopied 2\n");

    /// <summary>
    /// A member that fits implements the interface member, whether its type is written or inferred, and has its default values.
    /// An unrelated one has none of them.
    /// </summary>
    [Fact]
    public Task MemberThatFits_ComesBeforeTheExplicitDefault() => AssertRunsWithLibraryAsync(
        """
        public interface B { func F(n: Int = 8): String; func G(n: Int = 8): String }
        public interface J : B { override func B.F(n: Int) = "J$n"; override func B.G(n: Int) = "J$n" }
        public open class X { open func F(n: Int) = "X$n"; func G(n: Int) = n }
        public abstract class C : X(), J
        """,
        """
        class D : X(), J
        class E : C() { override func F(n: Int) = "E$n" }
        func Main() {
            Print("${D().F()} ${(D() as B).F()} ${D().G(1)} ${(D() as B).G()}")
            Print("${E().F()} ${(E() as B).F()} ${E().G(1)} ${(E() as B).G()}")
        }
        """,
        "X8 X8 1 J8\nE8 E8 1 J8\n");

    /// <summary>
    /// An override of the unrelated member is unrelated too, unless its more specific type fits and the class lists the interface.
    /// </summary>
    [Fact]
    public Task OverrideOfAnUnrelatedMember_ImplementsOnlyWhatItFits() => AssertRunsWithLibraryAsync(
        """
        public interface B { func F(): String; func G(): String }
        public interface J : B { override func B.F() = "J"; override func B.G() = "J" }
        public abstract class X { abstract func F(): Int; open func G(): Any = "X" }
        public abstract class C : X(), J
        """,
        """
        class D : X(), J { override func F() = 1; override func G(): String = "D" }
        class E : C() { override func F() = 2; override func G(): String = "E" }
        func Main() {
            Print("${(D() as B).F()} ${D().F()} ${(D() as B).G()} ${D().G()}")
            Print("${(E() as B).F()} ${E().F()} ${(E() as B).G()} ${E().G()}")
        }
        """,
        "J 1 D D\nJ 2 J E\n");

    /// <summary>
    /// An override implements the interface member again if no written type says that it is unrelated (rule 4.10.6). A type
    /// of the override or of the overridden member settles it.
    /// </summary>
    [Theory]
    [InlineData("func F(n: Int) = n", "func F(n: Int) = n + 1", "SILK2126 4:34: 'F' returns 'Int', but 'B.F' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("func F(n: Int): Int = n", "func F(n: Int) = n + 1", null)]
    [InlineData("func F(n: Int) = n", "func F(n: Int): Int = n + 1", null)]
    public async Task OverrideWithoutAWrittenType_ImplementsTheMemberAgain(string overridden, string overriding, string? expected)
    {
        var program = $$"""
            interface B { func F(n: Int = 8): String }
            interface J : B { override func B.F(n: Int) = "J$n" }
            open class X { open {{overridden}} }
            class D : X(), J { override {{overriding}} }
            func Main() { Print("${(D() as B).F()} ${D().F(1)}") }
            """;
        if (expected is null)
            await AssertRunsAsync(program, "J8 2\n");
        else
            AssertDiagnostics(program, expected);
    }

    /// <summary>
    /// A call in a body whose type is inferred finds the default value of the interface, whatever is inferred first.
    /// </summary>
    [Theory]
    [InlineData(
        """
        open class X { open func F(n: Int): String = "X$n" }
        class D : X(), J { override func F(n: Int) = super.F() }
        func Main() { Print("${D().F(1)} ${(D() as B).F()}") }
        """,
        "X8 X8")]
    [InlineData(
        """
        open class X { func F(n: Int) = D().F("a"); func F(s: String, m: Int = 2) = s }
        class D : X(), J
        func Main() { Print("${D().F(1)} ${D().F()}") }
        """,
        "a a")]
    [InlineData(
        """
        open class X { open func F(n: Int) = E().F() }
        class D : X(), J { override func F(n: Int) = "D$n" }
        open class Y { open func F(n: Int) = "Y$n" }
        class E : Y(), J { override func F(n: Int) = "E$n" }
        func Main() { Print("${(D() as B).F()} ${D().F()} ${X().F(1)}") }
        """,
        "D8 D8 E8")]
    [InlineData(
        """
        open class X : B { override func B.F(n: Int) = "X$n"; open func F(n: Int) = E().F() }
        class D : X(), B { override func F(n: Int) = "D$n" }
        open class Y : B { override func B.F(n: Int) = "Y$n"; open func F(n: Int) = "y$n" }
        class E : Y(), B { override func F(n: Int) = "E$n" }
        func Main() { Print("${(D() as B).F()} ${D().F()} ${X().F(1)}") }
        """,
        "D8 D8 E8")]
    public Task DefaultValueInABodyWithAnInferredType_IsThatOfTheInterface(string program, string output) => AssertRunsAsync(
        $$"""
        interface B { func F(n: Int = 8): String }
        interface J : B { override func B.F(n: Int) = "J$n" }
        {{program}}
        """,
        $"{output}\n");

    /// <summary>
    /// A call whose type is inferred before the class that it is made on is checked takes the overload that accepts it, although
    /// the unrelated member has no written type.
    /// </summary>
    [Theory]
    [InlineData("open class V { func F() = \"none\" }; open class X : V() { func F(n: Int) = n }", "X(), J", "none")]
    [InlineData("open class X { func F(n: Int) = n; func F(s: String = \"q\") = s }", "X(), J", "q")]
    [InlineData("open class X { func F(n: Int) = n }; interface K { func F(n: Int = 9): Int }", "X(), J, K", "9")]
    [InlineData("open class X { func F(n: Int) = n }; interface K { func F(m: String = \"k\"): String = m }", "X(), J, K", "k")]
    public Task CallInferredBeforeTheClass_IgnoresTheUnrelatedMember(string classes, string supertypes, string output) => AssertRunsAsync(
        $$"""
        class C : W(), I
        open class W { func Z() = D().F() }
        interface A { func Z(): Int }
        interface I : A { override func A.Z() = 1 }
        interface B { func F(n: Int = 8): String }
        interface J : B { override func B.F(n: Int) = "J$n" }
        {{classes.Replace("; interface", "\ninterface", StringComparison.Ordinal).Replace("; open", "\nopen", StringComparison.Ordinal)}}
        class D : {{supertypes}}
        func Main() { Print(C().Z()) }
        """,
        $"{output}\n");

    /// <summary>
    /// A call without an argument takes the overload that accepts it, although the unrelated member has no written type and the type
    /// of another member is being inferred from the call. A member that fits has the default value.
    /// </summary>
    [Theory]
    [InlineData("G(n: Int = 8): String", "self.G()", "open func G(n: Int) = Make(n)", "", "none")]
    [InlineData("G(n: Int = 8) = Text(n)", "self.G()", "open func G(n: Int) = Make(n)", "", "none")]
    [InlineData("G(n: Int = 8): String", "G()", "open func G(n: Int) = Make(n)", "", "none")]
    [InlineData("G(n: Int = 8): String", "Id(true ? self.G() : \"x\")", "open func G(n: Int) = Make(n)", "", "none")]
    [InlineData("G(n: Int = 8): String", "super.G()", "open func G(n: Int) = Make(n)", "override func G(n: Int): Any = n", "none")]
    [InlineData("G(n: Int = 8): String", "self.G()", "open func G(n: Int) = \"X$n\"", "", "X8")]
    [InlineData("G(n: Int = 8): String", "super.G()", "open func G(n: Int) = \"X$n\"", "override func G(n: Int): String = \"D\"", "X8")]
    [InlineData("G(n: Int = 8): String", "self.G()", "open func G(n: Int) = Make(n)", "override func G(n: Int) = \"D$n\"", "D8")]
    public Task CallInTheInferredTypeOfAnotherMember_IgnoresTheUnrelatedMember(string method, string call, string member, string ofClass, string output) => AssertRunsAsync(
        $$"""
        interface B { func F(n: Int = 8): String; func {{method}} }
        interface J : B { override func B.F(n: Int) = "J"; override func B.G(n: Int) = "J" }
        open class V { func G() = "none" }
        open class X : V() { func F(n: Int) = "${D().T()}"; {{member}} }
        class D : X(), J { func T() = {{call}}; {{ofClass}} }
        func Make(n: Int): Any = n
        func Text(n: Int): String = "B"
        func Id(s: String) = s
        func Id(n: Int) = "Int"
        func Main() { Print(D().F(1)) }
        """,
        $"{output}\n");

    /// <summary>
    /// Such a call is not ambiguous with an overload that has a default value, its own or that of an interface method. It takes the
    /// default values of the interface method that the member does implement, also if the unrelated one has fewer.
    /// </summary>
    [Theory]
    [InlineData(
        """
        interface B { func F(n: Int = 8): String; func G(n: Int = 8): String }
        interface J : B { override func B.F(n: Int) = "J"; override func B.G(n: Int) = "J" }
        open class X { func F(n: Int) = "${D().T()}"; func G(n: Int) = Make(n); func G(s: String = "s") = s }
        class D : X(), J { func T() = self.G() }
        """,
        "s")]
    [InlineData(
        """
        interface B { func F(n: Int = 8): String; func G(n: Int = 8): Int; func G(s: String = "d"): Int }
        interface J : B { override func B.F(n: Int) = "J"; override func B.G(n: Int) = 1; override func B.G(s: String) = 1 }
        open class X { func F(n: Int) = "${D().T()}"; func G(s: String) = 4; func G(n: Int) = Make(n) }
        class D : X(), J { func T() = self.G() }
        """,
        "4")]
    [InlineData(
        """
        interface B { func F(n: Int = 8): String; func G(n: Int = 8): String }
        interface J : B { override func B.F(n: Int) = "J"; override func B.G(n: Int) = "J" }
        interface K { func G(n: Int = 9): Int }
        open class X { func F(n: Int) = "${D().T()}"; func G(n: Int) = n }
        class D : X(), J, K { func T() = self.G() }
        """,
        "9")]
    [InlineData(
        """
        interface B { func F(n: Int = 8): String; func G(n: Int, m: Int = 2): String }
        interface J : B { override func B.F(n: Int) = "J"; override func B.G(n: Int, m: Int) = "J" }
        interface K { func G(n: Int = 5, m: Int = 6): Int }
        open class X { func F(n: Int) = "${D().T()}"; func G(n: Int, m: Int) = n * 10 + m }
        class D : X(), J, K { func T() = self.G() }
        """,
        "56")]
    [InlineData(
        """
        interface B { func F(n: Int = 8): String; func G(n: Int, m: Int = 2): String }
        interface J : B { override func B.F(n: Int) = "J"; override func B.G(n: Int, m: Int) = "J" }
        interface K { func G(n: Int = 5, m: Int = 6): Int }
        open class V { func G() = "none" }
        open class X : V() { func F(n: Int) = "${D().T()}"; func G(n: Int, m: Int) = n * 10 + m }
        class D : X(), J, K { func T() = Two(true ? self.G() : self.G(), X().G(1, 2)) }
        func Two(s: String, n: Int) = "String $s"
        func Two(s: Int, n: Int) = "Int $s"
        """,
        "Int 56")]
    public Task CallInTheInferredTypeOfAnotherMember_HasTheRightDefaultValues(string declarations, string output) => AssertRunsAsync(
        $$"""
        {{declarations}}
        func Make(n: Int): Any = n
        func Main() { Print(D().F(1)) }
        """,
        $"{output}\n");

    /// <summary>
    /// A C# interface with a body for the interface method makes the member unrelated in the same way, and in an abstract class a
    /// member that does not fit is unrelated without one.
    /// </summary>
    [Theory]
    [InlineData(
        """
        import System
        interface B { func F(n: Int = 8): String }
        interface J : B { override func B.F(n: Int) = "J" }
        open class V { func Next() = "none" }
        open class X : V() { func F(n: Int) = "${D().T()}"; func Next(by: Int) = Two(by) }
        class D : X(), J, INumberStepper { func T() = self.Next() }
        func Two(n: Int): Int = n
        func Main() { Print(D().F(1)) }
        """)]
    [InlineData(
        """
        interface B { func F(n: Int = 8): String; func G(n: Int = 8): String }
        open class V { func G() = "none" }
        open class X : V() { func F(n: Int) = "${E().T()}"; open func G(n: Int) = Make(n) }
        abstract class D : X(), B { func T() = self.G() }
        class E : D() { override func G(n: Int): String = "E" }
        func Make(n: Int): Any = n
        func Main() { Print(X().F(1)) }
        """)]
    public Task CallInTheInferredTypeOfAnotherMember_IgnoresAMemberThatIsUnrelatedWithoutAnExplicitOne(string program)
        => AssertRunsAsync(program, "none\n", TestReferences.WithLibrary);

    /// <summary>
    /// The type of an override can depend on a call on <c>super</c> that chooses among overloads, because the override itself does
    /// not count.
    /// </summary>
    [Fact]
    public Task TypeOfTheOverride_CanDependOnACallOnSuper() => AssertRunsAsync(
        """
        interface B { func F(n: Int = 8): String; func G(n: Int = 8): String }
        interface J : B { override func B.F(n: Int) = "J"; override func B.G(n: Int) = "J" }
        open class V { func G() = "none" }
        open class X : V() { func F(n: Int) = "${D().G(1)}"; open func G(n: Int) = Make(n) }
        class D : X(), J { override func G(n: Int) = "D${super.G()}" }
        func Make(n: Int): Any = n
        func Main() { Print(D().F(1)) }
        """,
        "Dnone\n");

    /// <summary>
    /// The type of the interface method can depend on such a call if no other overload accepts it, whether there are others or not.
    /// The type of the member can tell that another interface with default values does not matter.
    /// </summary>
    [Theory]
    [InlineData("", "B")]
    [InlineData("func G(a: Int, b: Int) = \"ab\"", "B")]
    [InlineData("", "B, K")]
    [InlineData("", "K, B")]
    public Task TypeOfTheInterfaceMethod_CanDependOnACallWithoutOtherOverloads(string member, string interfaces) => AssertRunsAsync(
        $$"""
        interface B { func F(n: Int = 8): String; func G(n: Int = 8) = Text(D().F(1)) }
        interface K { func G(n: Int = 9): Int }
        interface J : {{interfaces}} { override func B.F(n: Int) = "J"; override func B.G(n: Int) = "J"{{(interfaces == "B" ? "" : "; override func K.G(n: Int) = 1")}} }
        open class X { func F(n: Int) = "${D().T()}"; func G(n: Int) = "X$n"; {{member}} }
        class D : X(), J { func T() = self.G() }
        func Text(s: String): String = s
        func Main() { Print(D().F(1)) }
        """,
        "X8\n");

    /// <summary>
    /// The member can turn out not to fit after such a call was bound. It then has no default value, as in any other body.
    /// </summary>
    [Theory]
    [InlineData("open class W { func Z() = D().F() }; open class X { func F(n: Int) = n }", "1:242")]
    [InlineData("open class X { func F(n: Int) = n }; open class W { func Z() = D().F() }", "1:279")]
    public void DefaultValueOfAnUnrelatedMember_IsNotAssumed(string classes, string position) => AssertDiagnostics(
        $"interface B {{ func F(n: Int = 8): String }}; interface J : B {{ override func B.F(n: Int) = \"J\" }}; interface A {{ func Z(): Int }}; interface I : A {{ override func A.Z() = 1 }}; class C : W(), I; class D : X(), J; {classes}; func Main() {{ }}",
        $"SILK2050 {position}: No argument for parameter 'n' of 'X.F'");

    /// <summary>
    /// So it is where the call itself gives the type that tells whether the member fits.
    /// </summary>
    [Fact]
    public void DefaultValueThatDependsOnItsOwnCall_IsNotAssumed() => AssertDiagnostics(
        """
        interface B { func F(n: Int = 8) = "${D().F()}" }
        interface J : B { override func B.F(n: Int) = "J" }
        open class X { func F(n: Int): Int = n }
        class D : X(), J
        func Main() { }
        """,
        "SILK2050 1:45: No argument for parameter 'n' of 'X.F'");

    /// <summary>
    /// The member must fit all the interface members that override one another. .NET would take one that fits only the first of
    /// them, also one of a C# class, and a method for an accessor.
    /// </summary>
    [Fact]
    public async Task MemberThatDotNetWouldTake_DoesNotReplaceTheExplicitDefault()
    {
        const string Base = "public open class X { open func F(): Any = \"X\"; open func get_P(): Int = 5 }";
        const string Program = """
            interface A { func F(): Any; let P: Int }
            interface B : A { override func F(): String }
            interface J : B { override func B.F() = "J"; override var A.P: Int get() = 1 }
            class D : X(), J
            abstract class C : X(), J
            class E : C()
            func Main() {
                Print("${(D() as A).F()} ${(D() as B).F()} ${D().F()} ${(D() as A).P}")
                Print("${(E() as A).F()} ${(E() as B).F()} ${E().F()} ${(E() as A).P}")
            }
            """;
        await AssertRunsWithLibraryAsync(Base, Program, "J J X 1\nJ J X 1\n");
        using var dotNet = SilkLibrary.OfAnotherLanguage("DotNet", $"{Base}; func Main() {{ }}");
        await AssertRunsAsync(Program, "J J X 1\nJ J X 1\n", dotNet.Options);
    }

    /// <summary>
    /// An abstract class of a library can leave out a property for which it inherits only a getter.
    /// </summary>
    [Fact]
    public Task PropertyThatALibraryLeavesOut_RunsTheExplicitDefault() => AssertRunsWithLibraryAsync(
        $"{Interfaces}\npublic open class X {{ open func Work(hours: Int) = 5; open let P = 6 }}\npublic abstract class C : X(), B",
        """
        class D : C(), J
        func Main() { let d: B = D(); d.P = 9; Print("${d.Work(1)} ${d.P} ${D().Work(1)} ${D().P}") }
        """,
        "J set\nJ 1 5 6\n");

    /// <summary>
    /// A property with a setter needs exactly the type of each member that it implements (rule 4.9.1). One that fits only the
    /// override is unrelated too, but still an error beside a plain default.
    /// </summary>
    [Theory]
    [InlineData("", "class D : X(), J")]
    [InlineData("public open class C : X()", "class D : C(), J")]
    [InlineData("public abstract class C : X(), B", "class D : C(), J")]
    [InlineData("public abstract class C : X(), J", "class D : C()")]
    public Task PropertyWithASetterThatFitsOnlyTheOverride_IsUnrelated(string baseClass, string program) => AssertRunsWithLibraryAsync(
        $$"""
        public interface A { let P: Any }
        public interface B : A { override let P: String }
        public interface J : B { override var B.P: String get() = "J" }
        public open class X { open var P: String = "x" }
        {{baseClass}}
        """,
        $$"""
        {{program}}
        func Main() { Print("${(D() as A).P} ${(D() as B).P} ${D().P}") }
        """,
        "J J x\n");

    /// <summary>
    /// What a C# class runs for an interface of its own comes before the explicit default (rule 4.11), although a class of Silk
    /// between them has an unrelated member. A member of that class that fits implements the interface member instead.
    /// </summary>
    [Theory]
    [InlineData("public open class C : Hermit() { let Target: Any = \"C\" }", "class D : C(), J", "hermit")]
    [InlineData("public abstract class C : Hermit() { let Target: Any = \"C\" }", "class D : C(), J", "hermit")]
    [InlineData("public open class C0 : Hermit() { let Target: Any = \"C\" }\npublic open class C : C0()", "class D : C(), J", "hermit")]
    [InlineData("public open class C : Hermit(), J { let Target: Any = \"C\" }", "class D : C()", "hermit")]
    [InlineData("public open class C : Hermit() { let Target: String = \"C\" }", "class D : C(), J", "C")]
    public Task WhatADotNetClassRunsForItsOwnInterface_ComesBeforeTheExplicitDefault(string classes, string program, string output) => AssertRunsWithLibraryAsync(
        $$"""
        public interface J : IGreeter { override var IGreeter.Target: String get() = "J" }
        {{classes}}
        """,
        $$"""
        {{program}}
        func Main() { let d = D(); Print("${(d as IGreeter).Target} ${d.Target}") }
        """,
        $"{output} C\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// An abstract class that leaves the members out keeps the type of none: the member of its base class fits only the first
    /// interface member, but the explicit default runs for both. So it does where the abstract class has the default itself.
    /// </summary>
    [Theory]
    [InlineData("public abstract class C : X(), B", "class D : C(), J")]
    [InlineData("public abstract class C : X(), J", "class D : C()")]
    [InlineData("", "abstract class C : X(), B; class D : C(), J")]
    public Task MemberThatFitsAPart_DoesNotRunBelowAnAbstractClass(string baseClass, string program) => AssertRunsWithLibraryAsync(
        $$"""
        public interface A { func F(): Any; let P: Any }
        public interface B : A { override func F(): String; override let P: String }
        public interface J : B { override func B.F() = "J"; override var B.P: String get() = "JP" }
        public open class X { func F(): Any = 5; let P: Any = 6 }
        {{baseClass}}
        """,
        $$"""
        {{program}}
        func Main() {
            let d = D()
            Print("${(d as A).F()} ${(d as B).F()} ${d.F()} ${(d as A).P} ${(d as B).P} ${d.P}")
        }
        """,
        "J J 5 JP JP 6\n");

    /// <summary>
    /// Another interface can have a member that the unrelated one implements.
    /// </summary>
    [Fact]
    public Task UnrelatedMember_ImplementsAnotherInterface() => AssertRunsWithLibraryAsync(
        """
        public interface B { func F(): String }
        public interface J : B { override func B.F() = "J" }
        public interface K { func F(): Int }
        public open class X { func F() = 1 }
        """,
        """
        class D : X(), J, K
        func Main() { Print("${(D() as B).F()} ${(D() as K).F()} ${D().F()}") }
        """,
        "J 1 1\n");

    /// <summary>
    /// Whether the member fits can depend on a type that is inferred from a use of the class. That is no cycle.
    /// </summary>
    [Fact]
    public Task InferredTypeOfTheMember_CanDependOnTheClass() => AssertRunsAsync(
        """
        class C : W(), I
        class D : X(), J
        open class W { func Z() = D().F() }
        open class X { func F(n: Int) = "X$n"; func G(n: Int) = Other(); func G(s: String) = s; func H(n: Int): Int = n }
        interface A { func Z(): Int }
        interface I : A { override func A.Z() = 1 }
        interface B { func F(n: Int = 8): String; func G(n: Int = 8): Int; func H(n: Int = 8) = D().H(1) }
        interface J : B { override func B.F(n: Int) = "J"; override func B.G(n: Int) = 2; override func B.H(n: Int) = 3 }
        func Other() = D().G("other")
        func Main() { Print("${C().Z()} ${(C() as A).Z()} ${(D() as B).F()} ${D().G(1)} ${(D() as B).G()} ${D().H()}") }
        """,
        "X8 1 X8 other 2 8\n");

    /// <summary>
    /// On <c>super</c>, the member of the base class has the default values of the interface only if it would implement that
    /// without the override (rules 4.9.3 and 4.10.6). It does not where the base class implements the interface explicitly, so
    /// the call takes the overload that needs no argument.
    /// </summary>
    [Fact]
    public Task DefaultValueOnSuper_ComesOnlyWithAMemberThatImplementsTheInterface() => AssertRunsWithLibraryAsync(
        """
        public interface B { func F(n: Int = 8): String }
        public interface J : B { override func B.F(n: Int) = "J$n" }
        public interface K { func F(n: Int = 9): String }
        public open class V { func F() = "none" }
        public open class X : V(), B { override func B.F(n: Int) = "B$n"; open func F(n: Int) = "X$n" }
        public open class Y : X()
        public open class Again : X(), B { override func F(n: Int) = "Again$n" }
        public open class Plain { open func F(n: Int) = "Plain$n" }
        """,
        """
        class C : X(), B { override func F(n: Int): String = "C$n " + super.F() }
        class D : Y(), B { override func F(n: Int): String = "D$n " + super.F() }
        class E : X(), J { override func F(n: Int): String = "E$n " + super.F() }
        class G : X(), K { override func F(n: Int): String = "G$n " + super.F(); func Of() = super<X>.F() }
        class H : Again(), B { override func F(n: Int): String = "H$n " + super.F() }
        class L : Plain(), B { override func F(n: Int): String = "L$n " + super.F() }
        class M : Plain(), J { override func F(n: Int): String = "M$n " + super.F() }
        func Main() {
            Print("${C().F(1)}, ${D().F(1)}, ${E().F(1)}")
            Print("${G().F(1)}, ${G().Of()}, ${H().F(1)}, ${L().F(1)}, ${M().F(1)}")
        }
        """,
        "C1 none, D1 none, E1 none\nG1 X9, none, H1 Again8, L1 Plain8, M1 Plain8\n");

    /// <summary>
    /// The member also has the default values that it has on the base class, whatever the type itself adds or implements
    /// explicitly.
    /// </summary>
    [Fact]
    public Task DefaultValueOnSuper_IsThatOfTheBaseClass() => AssertRunsWithLibraryAsync(
        """
        public interface A { func F(n: Int = 8): Any }
        public interface B : A { override func F(n: Int): String }
        public open class X { open func F(n: Int): Any = "X$n" }
        public open class Y : X(), A
        """,
        """
        class C : Y(), A { override func A.F(n: Int) = "C"; func T() = super.F() }
        class D : Y(), B { override func F(n: Int): String = "D"; func T() = super.F() }
        open class Z : Y(), B { override func F(n: Int): String = "Z$n ${super.F()}" }
        class W : Z(), B { override func F(n: Int): String = "W$n ${super.F()}" }
        func Main() { Print("${C().T()}, ${D().T()}, ${W().F()}") }
        """,
        "X8, X8, W8 Z8 X8\n");

    /// <summary>
    /// A member that is not <c>public</c> implements nothing, and neither does one whose type does not fit. An abstract class can
    /// have either beside the interface.
    /// </summary>
    [Theory]
    [InlineData("protected open func F(n: Int) = \"X$n\"")]
    [InlineData("open func F(n: Int): Any = \"X$n\"")]
    public Task DefaultValueOnSuperOfAnAbstractClass_ComesOnlyWithAMemberThatFits(string member) => AssertRunsWithLibraryAsync(
        $$"""
        public interface B { func F(n: Int = 8): String }
        public open class V { func F() = "none" }
        public open class X : V() { {{member}} }
        """,
        """
        abstract class C : X(), B { func T(): Any = super.F() }
        class D : C(), B { override func B.F(n: Int) = "D" }
        func Main() { Print("${D().T()}") }
        """,
        "none\n");

    /// <summary>
    /// A member that does not fit has no default values of the interface on an abstract class either, nor on <c>super</c> in its
    /// subclasses. It keeps those that it has on the base class.
    /// </summary>
    [Fact]
    public Task DefaultValueOnAnAbstractClass_ComesOnlyWithAMemberThatFits() => AssertRunsWithLibraryAsync(
        """
        public interface A { func G(n: Int = 9): Any }
        public interface B : A { func F(n: Int = 8): String; override func G(n: Int): String }
        public open class V { func F() = "none" }
        public open class X : V() { open func F(n: Int): Any = "X$n"; open func G(n: Int): Any = "X$n" }
        public open class Y : X(), A
        public abstract class C : Y(), B { func S() = "${self.F()} ${self.G()} ${super.F()} ${super.G()}" }
        """,
        """
        class D : C(), B { override func B.F(n: Int) = "D$n"; override func B.G(n: Int) = "D$n"; func T() = "${super.F()} ${super.G()}" }
        class E : C(), B { override func F(n: Int): String = "E$n"; override func G(n: Int): String = "E$n"; func T() = "${super.F()} ${super.G()}" }
        func Main() {
            let c: C = E()
            Print("${D().S()}, ${D().T()}")
            Print("${E().S()}, ${E().T()}, ${c.F()} ${c.G()}")
        }
        """,
        "none X9 none X9, none X9\nnone E9 none X9, none X9, none E9\n");

    /// <summary>
    /// Without such an overload the argument is missing, also where the member of the base class is unrelated to the interface
    /// because of its type, or where the type itself implements the interface explicitly. An abstract class can have an unrelated
    /// member beside the interface, so that is so on <c>self</c> there too.
    /// </summary>
    [Theory]
    [InlineData("class C : X(), B { override func F(n: Int): String = super.F() }", "1:62", "X")]
    [InlineData("class C : X(), J { override func F(n: Int): String = super.F() }", "1:62", "X")]
    [InlineData("class C : X(), B { override func F(n: Int) = super.F() }", "1:54", "X")]
    [InlineData("class C : Other(), J { override func F(n: Int): String = \"C\"; func G(): Any = super.F() }", "1:87", "Other")]
    [InlineData("class C : Other(), B { override func F(n: Int): String = \"C\"; func G(): Any = super.F() }", "1:87", "Other")]
    [InlineData("abstract class C : Other(), B { func G(): Any = self.F() }", "1:56", "Other")]
    [InlineData("class C : Below(), B { override func B.F(n: Int) = \"C\"; func G(): Any = super.F() }", "1:81", "Other")]
    [InlineData("class C : Below(), B { override func F(n: Int): String = \"C\"; func G(): Any = super.F() }", "1:87", "Other")]
    [InlineData("class C : Plain(), B { override func B.F(n: Int) = \"C\"; func G() = super.F() }", "1:76", "Plain")]
    public void DefaultValueOfAnUnrelatedBaseMember_IsMissing(string program, string position, string owner) => AssertDiagnosticsAsInOneProgram(
        TestReferences.WithLibrary,
        """
        public interface B { func F(n: Int = 8): String }
        public interface J : B { override func B.F(n: Int) = "J$n" }
        public open class X : B { override func B.F(n: Int) = "B$n"; open func F(n: Int) = "X$n" }
        public open class Other { open func F(n: Int): Any = n }
        public abstract class Below : Other(), B
        public open class Plain { open func F(n: Int) = "Plain$n" }
        """,
        program,
        $"SILK2050 {position}: No argument for parameter 'n' of '{owner}.F'");

    /// <summary>
    /// A call on <c>super</c> can be bound before it is known whether the member of the base class fits the interface.
    /// </summary>
    [Theory]
    [InlineData("B")]
    [InlineData("J")]
    public async Task DefaultValueOnSuper_IsNotAssumedForAMemberWithAnotherType(string implemented)
    {
        await AssertRunsAsync(ProgramWith("String"), "8 D1\n");
        AssertDiagnostics(ProgramWith("Any"), "SILK2050 5:80: No argument for parameter 'n' of 'X.G'");

        string ProgramWith(string type) => $$"""
            interface B { func F(n: Int = 8): String; func G(n: Int = 8): String }
            interface J : B { override func B.F(n: Int) = "J"; override func B.G(n: Int) = "J" }
            open class X { func F(n: Int) = "${D().T()}"; open func G(n: Int) = Make(n) }
            func Make(n: Int): {{type}} = "$n"
            class D : X(), {{implemented}} { override func G(n: Int): String = "D$n"; func T() = super.G() }
            func Main() { Print("${D().F()} ${D().G(1)}") }
            """;
    }

    /// <summary>
    /// A body that a C# interface gives to a member settles a conflict in the same way.
    /// </summary>
    [Theory]
    [InlineData("5", "5 text 5")]
    [InlineData("true", "1 text true")]
    public Task BodyOfADotNetInterfaceThatSettlesAConflict_RunsBesideAnUnrelatedMember(string value, string output) => AssertRunsWithLibraryAsync(
        $"public open class X {{ open func Read() = {value} }}",
        """
        class D : X(), IMixedSource
        func Main() { Print("${(D() as INumberSource).Read()} ${(D() as ITextSource).Read()} ${D().Read()}") }
        """,
        $"{output}\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// A property of a C# class that has the type but lacks the setter is an error (rule 4.10.3), wherever the two come together.
    /// </summary>
    [Theory]
    [InlineData("open let", "class D : X(), J")]
    [InlineData("let", "class D : X(), J")]
    [InlineData("open let", "class D : C(), J")]
    [InlineData("let", "class D : C(), J")]
    public void PropertyOfADotNetClassWithoutTheSetter_IsReported(string keyword, string program)
    {
        using var dotNet = SilkLibrary.OfAnotherLanguage("DotNet", $"public open class X {{ {keyword} P: Int = 1 }}; func Main() {{ }}");
        AssertDiagnosticsAsInOneProgram(dotNet.Options, $"{Interfaces}\npublic abstract class C : X(), B", program, "SILK2198 1:7: 'D' does not implement 'B.P: Int'");
    }

    /// <summary>
    /// What stays an error: a plain default is a member of the class, a base class has implemented a part of the members that
    /// override one another, several defaults remain, .NET would take a getter for one with a body that no bridge can call, and a
    /// C# class implements a part of the members.
    /// </summary>
    [Theory]
    [InlineData(
        "public interface B { func F(): String }; public interface J : B { override func F() = \"J\" }; public open class X { func F() = 1 }",
        "class D : X(), J",
        "SILK2225 1:31: 'D' cannot inherit both 'X.F' and 'J.F' because no return type fits both")]
    [InlineData(
        "public interface A { func F(): Any }; public interface B : A { override func F(): String }; public interface J : B { override func B.F() = \"J\" }; public open class X : A { override func F(): Any = 1 }",
        "class D : X(), J",
        "SILK2198 1:22: 'D' does not implement 'B.F(): String'")]
    [InlineData(
        "public interface B { func F(): String }; public interface J : B { override func B.F() = \"J\" }; public interface K : B { override func B.F() = \"K\" }; public open class X { func F() = 1 }",
        "class D : X(), J, K",
        "SILK2267 1:34: 'D' inherits 'F' from both 'J' and 'K'; override it to choose one")]
    [InlineData(
        "public interface B { func F(): String }; public interface J : B { override func B.F() = \"J\" }; public interface K : B { override func F() = \"K\" }; public open class X { func F() = 1 }",
        "abstract class D : X(), J, K",
        "SILK2267 1:43: 'D' inherits 'F' from both 'J' and 'K'; override it to choose one")]
    [InlineData(
        "public interface B { func F(n: Int = 8): String }; public interface J : B { override func B.F(n: Int) = \"J\" }; public interface K { func F(n: Int = 9): String }; public open class X { open func F(n: Int) = \"X\" }",
        "class D : X(), J, K { override func F(n: Int) = \"D\" }",
        "SILK2268 1:52: 'F' takes default values from both 'B.F' and 'K.F'; only one of them may declare defaults")]
    [InlineData(
        "public interface A { let P: Any }; public interface B : A { override let P: String }; public interface K : B { override var P: String get() = \"K\" }; public open class X { open var P: String = \"x\" }",
        "class D : X(), K",
        "SILK2225 1:31: 'D' cannot inherit both 'X.P' and 'A.P' because no return type fits both")]
    [InlineData(
        "public open class X { open let Value: Any = 1 }",
        "class D : X(), INumberedCell",
        "SILK2198 1:22: 'D' does not implement 'ICell.Value: Any'")]
    [InlineData(
        "public interface B { func Work(hours: Int): String }; public interface I : IWorker, B { override func Work(hours: Int): String }; public interface J : I { override func B.Work(hours: Int) = \"J\" }",
        "class D : OddWorker(), J",
        "SILK2225 1:39: 'D' cannot inherit both 'OddWorker.Work' and 'I.Work' because no return type fits both")]
    public void OtherConflicts_AreReported(string library, string program, string expected)
        => AssertDiagnosticsAsInOneProgram(TestReferences.WithLibrary, library.Replace("; public", "\npublic", StringComparison.Ordinal), $"import System; {program}", expected);
}
