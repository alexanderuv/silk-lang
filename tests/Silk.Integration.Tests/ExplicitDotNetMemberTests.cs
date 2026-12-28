using Silk.Compiler;
using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// A member that a C# class implements only explicitly is not a member of the classes that extend it, also if they list the
/// interface again (rule 4.10.3).
/// </summary>
public sealed class ExplicitDotNetMemberTests
{
    private const string Interfaces = """
        public interface E { let Target: String; func Dispose() }
        public interface J : E { override var Target: String get() = "J"; override func Dispose() { Print("J disposed") } }
        """;

    /// <summary>
    /// A use on the class means the default of another interface, in whatever order the class lists the two. A value of the C#
    /// interface keeps the explicit implementation.
    /// </summary>
    [Theory]
    [InlineData("", "class D : Hermit(), IGreeter, IDisposable, J")]
    [InlineData("", "class D : Hermit(), J, IGreeter, IDisposable")]
    [InlineData("public open class C : Hermit()", "class D : C(), IGreeter, IDisposable, J")]
    [InlineData("public open class C : Hermit(), IGreeter, IDisposable", "class D : C(), J")]
    [InlineData("public open class C : Hermit(), J", "class D : C(), IGreeter, IDisposable")]
    [InlineData("public open class C : Hermit(), IGreeter, IDisposable, J", "class D : C()")]
    [InlineData("public open class D : Hermit(), IGreeter, IDisposable, J", "")]
    [InlineData("public open class D : Hermit(), J, IGreeter, IDisposable", "")]
    public Task UseOnTheClass_MeansTheDefaultOfAnotherInterface(string classes, string program) => AssertRunsWithLibraryAsync(
        $"{Interfaces}\n{classes}",
        $$"""
        {{program}}
        func Main() {
            let d = D()
            Print(d.Target)
            d.Dispose()
            Print((d as IGreeter).Target)
            (d as IDisposable).Dispose()
        }
        """,
        "J\nJ disposed\nhermit\nhermit disposed\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// The same goes below a class of another language between the two of Silk.
    /// </summary>
    [Theory]
    [InlineData("", "IGreeter, IDisposable, J")]
    [InlineData("", "J, IGreeter, IDisposable")]
    [InlineData(", IGreeter, IDisposable", "J")]
    [InlineData(", IGreeter, IDisposable, J", "J")]
    [InlineData(", IGreeter, IDisposable, J", "IGreeter, IDisposable, J")]
    public Task UseBelowAClassOfAnotherLanguage_MeansTheDefaultOfAnotherInterface(string listedInLibrary, string listed)
        => WithClassBetweenAsync(
            $"{Interfaces}\npublic open class C : Hermit(){listedInLibrary}",
            options => AssertRunsAsync(
                $$"""
                import System
                class D : M(), {{listed}}
                func Main() { let d = D(); Print(d.Target); d.Dispose(); Print((d as IGreeter).Target) }
                """,
                "J\nJ disposed\nhermit\n",
                options));

    /// <summary>
    /// The same goes for a member that a class of Silk above the one of another language implements explicitly, also on
    /// <c>super</c>.
    /// </summary>
    [Theory]
    [InlineData("I, J")]
    [InlineData("J, I")]
    public Task UseBelowAClassOfAnotherLanguage_IsNotOfAnExplicitImplementationFurtherUp(string listed)
        => WithClassBetweenAsync(
            """
            public interface I { let Target: String; func F(): String = "I" }
            public interface J { var Target: String get() = "J"; func F(): String = "J" }
            public open class C : I { override let I.Target = "C"; override func I.F(): String = "CF" }
            """,
            options => AssertRunsAsync(
                $$"""
                class D : M(), {{listed}} { func Use() = "$Target ${F()} ${super.Target} ${super.F()}" }
                func Main() { let d = D(); Print("${d.Use()} ${d.Target} ${d.F()} ${(d as I).Target} ${(d as I).F()}") }
                """,
                "J J J J J J C CF\n",
                options));

    /// <summary>
    /// Without another member of the name, the error names the class of Silk.
    /// </summary>
    [Fact]
    public Task UseOfAnExplicitImplementationFurtherUp_IsReported()
        => WithClassBetweenAsync(
            "public interface J { func F(): String = \"J\" }; public open class C : J { override func J.F(): String = \"C\" }",
            static options =>
            {
                AssertDiagnostics(
                    options,
                    "class D : M(), J { func Use() { super.F(); F() } }; func Main() { }",
                    "SILK2315 1:39: 'C' implements 'J.F' only for 'J'; use it on '(self as J)'",
                    "SILK2315 1:44: 'C' implements 'J.F' only for 'J'; use it on '(self as J)'");
                return Task.CompletedTask;
            });

    /// <summary>
    /// The same goes for the code of the class, with <c>self</c>, <c>super</c> or neither.
    /// </summary>
    [Theory]
    [InlineData("IGreeter, IDisposable, J")]
    [InlineData("J, IGreeter, IDisposable")]
    public Task UseInTheClass_MeansTheDefaultOfAnotherInterface(string listed) => AssertRunsWithLibraryAsync(
        Interfaces,
        $$"""
        class D : Hermit(), {{listed}} {
            func Use() {
                Print("$Target ${self.Target} ${super.Target}")
                Dispose()
                self.Dispose()
                super.Dispose()
            }
        }
        func Main() { D().Use() }
        """,
        "J J J\nJ disposed\nJ disposed\nJ disposed\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// It makes no difference that the member of the C# interface has a default too, which the C# class replaces.
    /// </summary>
    [Theory]
    [InlineData("IGreeter, J")]
    [InlineData("J, IGreeter")]
    public Task UseOfAMemberWithADefaultInTheDotNetInterface_MeansTheDefaultOfAnotherInterface(string listed) => AssertRunsWithLibraryAsync(
        $$"""
        public interface E { let Greeting: String }
        public interface J : E { override var Greeting: String get() = "J" }
        public open class C : Grump(), {{listed}}
        """,
        $$"""
        class D : Grump(), {{listed}} { func Use() = super.Greeting }
        func Main() { Print("${C().Greeting} ${D().Greeting} ${D().Use()} ${(D() as IGreeter).Greeting}") }
        """,
        "J J J Grr\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// On <c>super</c>, a member that the class declares itself does not count.
    /// </summary>
    [Theory]
    [InlineData("IGreeter, IDisposable, J")]
    [InlineData("J, IGreeter, IDisposable")]
    public Task UseOnSuperInAnOverride_MeansTheDefaultOfAnotherInterface(string listed) => AssertRunsWithLibraryAsync(
        """
        public interface E { let Target: String; func Dispose(); func Greet(times: Int): String }
        public interface J : E {
            override var Target: String get() = "J"
            override func Dispose() { Print("J disposed") }
            override func Greet(times: Int): String = "J$times"
        }
        """,
        $$"""
        class D : Recluse(), {{listed}} {
            override var Target: String get() = "D" + super.Target
            override func Dispose() { Print("D disposed"); super.Dispose() }
            override func Greet(times: Int): String = "D" + super.Greet(times)
        }
        func Main() { let d = D(); Print("${d.Target} ${d.Greet(1)}"); d.Dispose() }
        """,
        "DJ DJ1\nD disposed\nJ disposed\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// Without another member of the name, such a use is reported too, and does not run the default of the C# interface.
    /// </summary>
    [Theory]
    [InlineData("Recluse", "override func Greet(times: Int): String = super.Greet(times)", "IGreeter.Greet", "1:96")]
    [InlineData("Recluse", "override func Dispose() { super.Dispose() }", "IDisposable.Dispose", "1:83")]
    [InlineData("Grump", "override let Greeting = \"D\"; func Use() = super.Greeting", "IGreeter.Greeting", "1:94")]
    [InlineData("Grump", "override let IGreeter.Greeting = \"D\"; protected let Greeting = \"P\"; func Use() = super.Greeting", "IGreeter.Greeting", "1:133")]
    public void UseOnSuperInAnOverride_IsReported(string baseClass, string members, string member, string position)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            "",
            $"import System; class D : {baseClass}(), {member.Split('.')[0]} {{ {members} }}",
            $"SILK2315 {position}: '{(member == "IDisposable.Dispose" ? "Hermit" : baseClass)}' implements '{member}' only for '{member.Split('.')[0]}', so 'super' cannot reach it");

    /// <summary>
    /// If an interface overrides members that several C# classes implement, the error names the interfaces of all of them.
    /// </summary>
    [Theory]
    [InlineData("IGreeter, IAddressed", "IGreeter", "IAddressed")]
    [InlineData("IAddressed, IGreeter", "IAddressed", "IGreeter")]
    public void UseOfAnOverrideOfSeveralMembers_IsReported(string extended, string first, string second)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            $"public interface K : {extended} {{ override var Target: String get() = \"K\" }}",
            "import System; class D : Recluse(), K; func Use() { D().Target }",
            $"SILK2315 1:57: 'D' implements 'Target' only for '{first}' and '{second}'; use it on '(D() as {first})' or '(D() as {second})'");

    /// <summary>
    /// A member of Silk that is not <c>public</c> cannot implement the interface (rule 4.11). An abstract class leaves that to
    /// its subclasses, and does not have the explicit implementation as a member either.
    /// </summary>
    [Theory]
    [InlineData("IGreeter, IDisposable, J")]
    [InlineData("J, IGreeter, IDisposable")]
    public Task UseOnAnAbstractClassBesideAMemberThatIsNotPublic_MeansTheDefaultOfAnotherInterface(string listed) => AssertRunsWithLibraryAsync(
        $$"""
        {{Interfaces}}
        public open class C : Hermit() { protected let Target = "C"; protected func Dispose() { } }
        """,
        $$"""
        abstract class A : C(), {{listed}}
        class D : A(), IGreeter, IDisposable, E {
            override let IGreeter.Target = "greeter"
            override func IDisposable.Dispose() { }
            override let E.Target = "D"
            override func E.Dispose() { Print("D disposed") }
        }
        func Main() { let a: A = D(); Print(a.Target); a.Dispose() }
        """,
        "D\nD disposed\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// A member that an abstract class leaves to its subclasses is meant as well.
    /// </summary>
    [Fact]
    public Task UseOnAnAbstractClass_MeansTheMemberThatItLeavesOut() => AssertRunsWithLibraryAsync(
        $$"""
        {{Interfaces}}
        public abstract class C : Hermit(), IGreeter, IDisposable, E { func Use() { Print(Target); Dispose() } }
        """,
        """
        class D : C(), E { override let E.Target: String = "D"; override func E.Dispose() { Print("D disposed") } }
        func Main() {
            let c: C = D()
            c.Use()
            Print(c.Target)
            c.Dispose()
            Print((c as IGreeter).Target)
        }
        """,
        "D\nD disposed\nD\nD disposed\nhermit\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// An override with a more specific type, which the explicit implementation does not fit, is a member of the class.
    /// </summary>
    [Fact]
    public Task MoreSpecificOverrideInAnInterface_IsAMemberOfTheClass() => AssertRunsWithLibraryAsync(
        """
        public interface T : ICloneable { override func Clone(): String }
        public abstract class C : Original(), T { func Use(): String = Clone() }
        """,
        """
        class D : C() { override func Clone(): String = "D" }
        func Main() { let c: C = D(); let copy: String = c.Clone(); Print("${c.Use()} $copy") }
        """,
        "D D\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// The class can have another member of the name, of any kind (rule 4.10.6), or inherit one.
    /// </summary>
    [Fact]
    public Task MemberOfAnotherKind_IsUnrelated() => AssertRunsWithLibraryAsync(
        "public interface M { func Target(): String = \"M\" }",
        """
        class A : Hermit(), IGreeter { func Target() = "A" }
        class B : Hermit(), IDisposable { let Dispose = "B" }
        class C : Hermit(), IGreeter, M
        func Main() {
            Print("${A().Target()} ${B().Dispose} ${C().Target()}")
            Print("${(A() as IGreeter).Target} ${(C() as IGreeter).Target}")
            (B() as IDisposable).Dispose()
        }
        """,
        "A B M\nhermit hermit\nhermit disposed\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// Without another member of the name, the error names the interface to convert the value to. So it does if an interface
    /// overrides the member of that one.
    /// </summary>
    [Fact]
    public void UseWithoutAnotherMember_IsReported()
    {
        const string Library = """
            public interface K : IGreeter { override var Target: String get() = "K" }
            public open class C : Hermit(), IGreeter, IDisposable
            public open class O : Hermit(), K
            """;
        const string Program = """
            class D : C() { func Use() { Print(Target); super.Dispose() } }
            func Use() { C().Target; C().Dispose(); D().Target; D().Dispose(); O().Target }
            """;
        LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            Library,
            $"import System; {Program}",
            $"SILK2315 1:51: {Property("self")}",
            $"SILK2315 1:66: {Method("self")}",
            $"SILK2315 2:18: {Property("C()")}",
            $"SILK2315 2:30: {Method("C()")}",
            $"SILK2315 2:45: {Property("D()")}",
            $"SILK2315 2:57: {Method("D()")}",
            $"SILK2315 2:72: {Property("O()")}");

        static string Property(string receiver) => $"'Hermit' implements 'IGreeter.Target' only for 'IGreeter'; use it on '({receiver} as IGreeter)'";
        static string Method(string receiver) => $"'Hermit' implements 'IDisposable.Dispose' only for 'IDisposable'; use it on '({receiver} as IDisposable)'";
    }

    /// <summary>
    /// A member of Silk that is not <c>public</c> comes before the explicit implementation and cannot implement the interface
    /// (rule 4.11). Only that is reported.
    /// </summary>
    [Fact]
    public void UseBesideAMemberThatIsNotPublic_IsNotReportedAgain()
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            "public open class C : Hermit() { protected let Target = \"C\" }",
            "import System; class D : C(), IGreeter; func Use() { D().Target }",
            "SILK2340 1:31: 'C.Target' cannot implement 'IGreeter.Target' because it is protected; implement it explicitly, as 'override let IGreeter.Target'");

    /// <summary>
    /// Such a member has nothing to do with one of another interface that has another type, so the class inherits both.
    /// </summary>
    [Theory]
    [InlineData("", "class D : Hermit(), IGreeter, IDisposable, J")]
    [InlineData("", "class D : Hermit(), J, IGreeter, IDisposable")]
    [InlineData("public interface K : IGreeter, IDisposable, J", "class D : Hermit(), K")]
    [InlineData("public open class C : Hermit(), IGreeter, IDisposable", "class D : C(), J")]
    [InlineData("public open class C : Hermit(), J", "class D : C(), IGreeter, IDisposable")]
    [InlineData("public open class C : Hermit(), IGreeter, IDisposable, J", "class D : C()")]
    [InlineData("public open class D : Hermit(), J, IGreeter, IDisposable", "")]
    public Task MemberOfAnotherType_ConflictsWithNoOther(string types, string program) => AssertRunsWithLibraryAsync(
        $"public interface J {{ var Target: Int get() = 5; func Dispose(): Int = 6 }}\n{types}",
        $$"""
        {{program}}
        func Main() {
            let d = D()
            Print("${d.Target} ${d.Dispose()} ${(d as J).Target} ${(d as J).Dispose()} ${(d as IGreeter).Target}")
            (d as IDisposable).Dispose()
        }
        """,
        "5 6 5 6 hermit\nhermit disposed\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// The same goes for a type that is inferred, and for one that differs from that of the C# interface only by boxing.
    /// </summary>
    [Theory]
    [InlineData("Hermit", "IDisposable", "Dispose()", "func Dispose() = 5")]
    [InlineData("Original", "ICloneable", "Clone()", "func Clone(): Int = 5")]
    [InlineData("Original", "ICloneable", "Clone()", "func Clone() = 5")]
    public Task MemberOfAnInferredOrAValueType_ConflictsWithNoOther(string baseClass, string @interface, string use, string member)
        => AssertRunsWithLibraryAsync(
            $"public interface J {{ {member} }}\npublic open class C : {baseClass}(), J, {@interface}",
            $$"""
            class D : {{baseClass}}(), {{@interface}}, J
            func Main() { Print("${C().{{use}}} ${D().{{use}}}") }
            """,
            "5 5\n",
            TestReferences.WithLibrary);

    /// <summary>
    /// A public member that the C# class has beside the explicit one is unrelated to it, too, and implements the member of the
    /// other interface.
    /// </summary>
    [Theory]
    [InlineData("", "class D : Sociable(), IGreeter, IDisposable, J")]
    [InlineData("", "class D : Sociable(), J, IGreeter, IDisposable")]
    [InlineData("public open class C : Sociable(), IGreeter, IDisposable", "class D : C(), J")]
    [InlineData("public open class C : Sociable(), IGreeter, IDisposable, J", "class D : C()")]
    public Task PublicMemberBesideTheExplicitOne_ImplementsThatOfAnotherInterface(string types, string program) => AssertRunsWithLibraryAsync(
        $"public interface J {{ let Target: Int; func Dispose(): Int = 6 }}\n{types}",
        $$"""
        {{program}}
        func Main() {
            let d = D()
            Print("${d.Target} ${d.Dispose()} ${(d as J).Target} ${(d as J).Dispose()} ${(d as IGreeter).Target}")
            (d as IDisposable).Dispose()
        }
        """,
        "7 8 7 8 sociable\nsociable disposed\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// An abstract class can leave the member of the other interface to its subclasses.
    /// </summary>
    [Fact]
    public Task MemberOfAnotherType_IsLeftOutByAnAbstractClass() => AssertRunsWithLibraryAsync(
        """
        public interface J { let Target: Int; func Dispose(): Int }
        public abstract class C : Hermit(), IGreeter, IDisposable, J { func Use() = "$Target ${Dispose()}" }
        """,
        """
        class D : C(), J { override let J.Target: Int = 5; override func J.Dispose(): Int = 6 }
        func Main() { Print("${D().Use()} ${(D() as IGreeter).Target}"); (D() as IDisposable).Dispose() }
        """,
        "5 6 hermit\nhermit disposed\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// The same goes for a member that a class of Silk above one of another language implements explicitly.
    /// </summary>
    [Theory]
    [InlineData("I, J")]
    [InlineData("J, I")]
    public Task MemberOfAnotherTypeFurtherUp_ConflictsWithNoOther(string listed)
        => WithClassBetweenAsync(
            """
            public interface I { let Target: String; func F(): String }
            public interface J { var Target: Int get() = 1; func F(): Int = 2 }
            public open class C : I { override let I.Target = "C"; override func I.F(): String = "CF" }
            """,
            options => AssertRunsAsync(
                $$"""
                class D : M(), {{listed}}
                func Main() { let d = D(); Print("${d.Target} ${d.F()} ${(d as I).Target} ${(d as I).F()}") }
                """,
                "1 2 C CF\n",
                options));

    /// <summary>
    /// The members of the other interfaces are still checked against one another, against what the class must implement, and
    /// against the members of Silk classes, which would implement both.
    /// </summary>
    [Theory]
    [InlineData("class D : Hermit(), IDisposable, J, K", "SILK2225 1:52: 'D' cannot inherit both 'J.Dispose' and 'K.Dispose' because no return type fits both")]
    [InlineData("class D : Hermit(), IDisposable, J, J2", "SILK2267 1:52: 'D' inherits 'Dispose' from both 'J' and 'J2'; implement it explicitly, as 'override func J.Dispose'")]
    [InlineData("class D : Hermit(), IDisposable, A", "SILK2198 1:22: 'D' does not implement 'A.Dispose(): Int'")]
    [InlineData("class D : C(), IDisposable, J", "SILK2225 1:44: 'D' cannot inherit both 'IDisposable.Dispose' and 'J.Dispose' because no return type fits both")]
    [InlineData(
        "class D : Hermit(), IDisposable, J { override func Dispose(): Int = 1 }",
        "SILK2126 1:78: 'Dispose' returns 'Int', but 'IDisposable.Dispose' returns 'Unit'; an override returns the same type or a reference type that is a subtype of it")]
    public void OtherMembers_AreStillChecked(string program, string error)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            """
            public interface J { func Dispose(): Int = 5 }
            public interface J2 { func Dispose(): Int = 6 }
            public interface K { func Dispose(): String = "K" }
            public interface A { func Dispose(): Int }
            public open class C : Hermit() { open func Dispose(): Int = 7 }
            """,
            $"import System; {program}",
            error);

    /// <summary>
    /// The type of an override in an interface can be inferred from a body that uses what is declared later, wherever the class
    /// is that lists the interface.
    /// </summary>
    [Theory]
    [InlineData("class D : Hermit(), K", "Clean()", "hermit disposed")]
    [InlineData("class D : Hermit(), K", "Later().Clean()", "hermit disposed")]
    [InlineData("class D : Hermit(), K, J", "Clean()", "hermit disposed")]
    [InlineData("class D : Hermit(), K { override func Dispose() { Print(\"D\") } }", "Clean()", "D")]
    [InlineData("class D : Hermit(), K { let Dispose = 1 }", "Clean()", "hermit disposed")]
    [InlineData("class D : Hermit(), K { let Dispose = 1 }", "Later().Clean()", "hermit disposed")]
    public Task OverrideInAnInterfaceWithAnInferredType_CanUseWhatIsDeclaredLater(string type, string body, string expected)
    {
        var types = $$"""
            public interface K : IDisposable { override func Dispose() = {{body}} }
            public interface J { func Dispose(): Int = 5 }
            public {{type}}
            public class Later { func Clean() { Print("later") } }
            public func Clean() { Print("clean") }
            """;
        return AssertRunsWithLibraryAsync(types, "func Main() { (D() as IDisposable).Dispose() }", $"{expected}\n", TestReferences.WithLibrary);
    }

    /// <summary>
    /// An inferred type that is more specific than that of the C# interface makes the override a member of the class, also for a
    /// use whose own type is being inferred.
    /// </summary>
    [Fact]
    public Task MoreSpecificInferredOverrideInAnInterface_IsAMemberOfTheClass() => AssertRunsWithLibraryAsync(
        """
        public interface T : ICloneable { override func Clone() = Text() }
        public abstract class C : Original(), T { func Use() = Clone() }
        public func Text() = "T"
        """,
        """
        class D : C(), T { override func Clone(): String = "D" }
        func Main() { let copy: String = (D() as C).Use(); Print(copy) }
        """,
        "D\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// A member of another kind hides such an override (rule 4.9.4), wherever the interface is and whether its type is written.
    /// </summary>
    [Theory]
    [InlineData("abstract class D : Original(), K { let Clone = 1 }", "1:55")]
    [InlineData("class D : Original(), K { let Clone = 1 }", "1:46")]
    [InlineData("class D : Original(), K { override let Clone: Int = 1 }", "1:55")]
    [InlineData("abstract class D(let Clone: Int) : Original(), K", "1:37")]
    [InlineData("abstract class D : Original(), K { class Clone { } }", "1:57")]
    public void MemberOfAnotherKindBesideAMoreSpecificOverride_IsReported(string program, string position)
    {
        foreach (var signature in new[] { "Clone()", "Clone(): String" })
        {
            LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
                TestReferences.WithLibrary,
                $"public interface K : ICloneable {{ override func {signature} = Text() }}; public func Text() = \"k\"",
                $"import System; {program}",
                $"SILK2129 {position}: 'Clone' would hide the inherited method 'K.Clone'");
        }
    }

    /// <summary>
    /// A type with an error, also an inferred one, says nothing about the class, so only that error is reported.
    /// </summary>
    [Theory]
    [InlineData("class D : Hermit(), K")]
    [InlineData("class D : Hermit(), K, J")]
    [InlineData("class D : Hermit(), K { let Dispose = 1 }")]
    public void OverrideInAnInterfaceWithABrokenType_CausesNoOtherError(string type)
    {
        const string Start = "import System; interface K : IDisposable { override func Dispose()";
        const string End = " }; interface J { func Dispose(): Int = 5 }; func Main() { }; ";
        AssertDiagnostics(TestReferences.WithLibrary, $"{Start}: Foo{End}{type}", "SILK2014 1:69: The type 'Foo' could not be found");
        AssertDiagnostics(TestReferences.WithLibrary, $"{Start} = Foo(){End}{type}", "SILK2002 1:70: The function 'Foo' does not exist");
    }

    /// <summary>
    /// A public method does not get the default values of a method that the C# class implements explicitly beside it (rule
    /// 4.9.3). One of Silk that overrides it implements the interface method again.
    /// </summary>
    [Fact]
    public void PublicMethodBesideTheExplicitOne_HasNoDefaultValuesOfIt()
    {
        const string Error = "No argument for parameter 'times' of 'TwoWayRunner.Run'";
        LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            "public open class C : TwoWayRunner(), IRunner",
            """
            import System
            class D : TwoWayRunner(), IRunner { func Use() { Run(); self.Run(); super.Run() } }
            class E : C()
            class F : TwoWayRunner(), IRunner { override func Run(times: Int) { super.Run() } }
            func Use() { D().Run(); C().Run(); E().Run(); F().Run() }
            """,
            $"SILK2050 2:54: {Error}",
            $"SILK2050 2:66: {Error}",
            $"SILK2050 2:79: {Error}",
            $"SILK2050 4:79: {Error}",
            $"SILK2050 5:22: {Error}",
            $"SILK2050 5:33: {Error}",
            $"SILK2050 5:44: {Error}");
    }

    /// <summary>
    /// It has those of another interface method, which it implements. Only one of these may declare any.
    /// </summary>
    [Theory]
    [InlineData("", "class D : TwoWayRunner(), IRunner, J")]
    [InlineData("", "class D : TwoWayRunner(), J, IRunner")]
    [InlineData("public open class C : TwoWayRunner(), IRunner", "class D : C(), J")]
    [InlineData("public open class C : TwoWayRunner(), J", "class D : C(), IRunner")]
    [InlineData("public open class C : TwoWayRunner(), IRunner, J", "class D : C()")]
    public Task PublicMethodBesideTheExplicitOne_HasTheDefaultValuesOfAnotherInterface(string types, string program) => AssertRunsWithLibraryAsync(
        $"public interface J {{ func Run(times: Int = 8) {{ }} }}\n{types}",
        $$"""
        {{program}}
        func Main() { D().Run(); (D() as J).Run(); (D() as IRunner).Run(); D().Run(1) }
        """,
        "public 8\npublic 8\nexplicit 3\npublic 1\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// Two other interfaces cannot both declare default values for it.
    /// </summary>
    [Fact]
    public void DefaultValuesOfTwoOtherInterfaces_AreReported()
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            "public interface J { func Run(times: Int = 8) }; public interface K { func Run(times: Int = 9) }",
            "import System; class D : TwoWayRunner(), IRunner, J, K",
            "SILK2268 1:54: 'Run' takes default values from both 'J.Run' and 'K.Run'; only one of them may declare defaults");

    /// <summary>
    /// If the explicit implementation only calls the public method, that one implements the interface method and has its default
    /// values.
    /// </summary>
    [Fact]
    public Task PublicMethodThatTheExplicitOneCalls_HasItsDefaultValues() => AssertRunsWithLibraryAsync(
        "public open class C : ForwardingRunner(), IRunner",
        """
        class D : ForwardingRunner(), IRunner
        func Main() { C().Run(); D().Run(); (D() as IRunner).Run() }
        """,
        "public 3\npublic 3\npublic 3\n",
        TestReferences.WithLibrary);

    /// <summary>
    /// A public method that hides the one which implements the interface method is unrelated to it, too: it implements that of
    /// another interface, and has only its default values.
    /// </summary>
    [Theory]
    [InlineData("IRunner, J")]
    [InlineData("J, IRunner")]
    public async Task PublicMethodThatHidesTheImplementation_IsUnrelated(string listed)
    {
        const string Interface = "public interface J { func Run(times: Int = 8): Int }";
        await AssertRunsWithLibraryAsync(
            $"{Interface}\npublic open class C : HidingRunner(), {listed}",
            $$"""
            class D : HidingRunner(), {{listed}}
            func Main() { Print("${C().Run()} ${D().Run()} ${(D() as J).Run()} ${D().Run(1)}"); (C() as IRunner).Run(); (D() as IRunner).Run() }
            """,
            "8 8 8 1\npublic 3\npublic 3\n",
            TestReferences.WithLibrary);
        AssertDiagnostics(
            TestReferences.WithLibrary,
            "import System; class D : HidingRunner(), IRunner; func Main() { D().Run() }",
            "SILK2055 1:69: No overload of 'HidingRunner.Run' accepts these arguments");
    }

    /// <summary>
    /// Runs <paramref name="assert"/> with a reference to <paramref name="library"/>, which has a class <c>C</c>, and to a class
    /// <c>M</c> of another language that extends it.
    /// </summary>
    private static async Task WithClassBetweenAsync(string library, Func<CompilationOptions, Task> assert)
    {
        using var compiled = new SilkLibrary("Lib", $"import System\n{library}\nfunc Main() {{ }}", TestReferences.WithLibrary);
        using var between = SilkLibrary.OfAnotherLanguage("Between", "public open class M : C()\nfunc Main() { }", compiled.Options);
        await assert(between.Options);
    }
}
