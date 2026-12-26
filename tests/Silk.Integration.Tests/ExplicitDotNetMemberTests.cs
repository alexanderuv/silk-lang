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
                    "SILK2315 1:39: 'C' implements 'J.F' only for 'J'; use it on '(... as J)'",
                    "SILK2315 1:44: 'C' implements 'J.F' only for 'J'; use it on '(... as J)'");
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
            $"SILK2315 {position}: '{(member == "IDisposable.Dispose" ? "Hermit" : baseClass)}' implements '{member}' only for '{member.Split('.')[0]}'; use it on '(... as {member.Split('.')[0]})'");

    /// <summary>
    /// If an interface overrides members that several C# classes implement, the error names the class of the same member.
    /// </summary>
    [Theory]
    [InlineData("IGreeter, IAddressed", "Hermit", "IGreeter")]
    [InlineData("IAddressed, IGreeter", "Recluse", "IAddressed")]
    public void UseOfAnOverrideOfSeveralMembers_IsReported(string extended, string implementing, string named)
        => LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            $"public interface K : {extended} {{ override var Target: String get() = \"K\" }}",
            "import System; class D : Recluse(), K; func Use() { D().Target }",
            $"SILK2315 1:57: '{implementing}' implements '{named}.Target' only for '{named}'; use it on '(... as {named})'");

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
        const string Property = "'Hermit' implements 'IGreeter.Target' only for 'IGreeter'; use it on '(... as IGreeter)'";
        const string Method = "'Hermit' implements 'IDisposable.Dispose' only for 'IDisposable'; use it on '(... as IDisposable)'";
        LibraryDefaultTests.AssertDiagnosticsAsInOneProgram(
            TestReferences.WithLibrary,
            Library,
            $"import System; {Program}",
            $"SILK2315 1:51: {Property}",
            $"SILK2315 1:66: {Method}",
            $"SILK2315 2:18: {Property}",
            $"SILK2315 2:30: {Method}",
            $"SILK2315 2:45: {Property}",
            $"SILK2315 2:57: {Method}",
            $"SILK2315 2:72: {Property}");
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
