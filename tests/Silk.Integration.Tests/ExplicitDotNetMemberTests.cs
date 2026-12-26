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
    public async Task UseBelowAClassOfAnotherLanguage_MeansTheDefaultOfAnotherInterface(string listedInLibrary, string listed)
    {
        using var library = new SilkLibrary(
            "Lib", $"import System\n{Interfaces}\npublic open class C : Hermit(){listedInLibrary}\nfunc Main() {{ }}", TestReferences.WithLibrary);
        using var between = SilkLibrary.OfAnotherLanguage("Between", "public open class M : C()\nfunc Main() { }", library.Options);
        await AssertRunsAsync(
            $$"""
            import System
            class D : M(), {{listed}}
            func Main() { let d = D(); Print(d.Target); d.Dispose(); Print((d as IGreeter).Target) }
            """,
            "J\nJ disposed\nhermit\n",
            between.Options);
    }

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
}
