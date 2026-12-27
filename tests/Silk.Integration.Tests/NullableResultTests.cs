using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Methods and properties of C# that may be null where the C# interface never is, and an interface of Silk that overrides the
/// member (the last point of rule 4.10.3). The parameters are in <see cref="NullableOverloadTests"/>.
/// </summary>
public sealed class NullableResultTests
{
    private const string Interfaces = """
        public interface Gives : IDonor {
            override func Give(): String = "Gives"
            override var Gift: String get() = "Gives"
        }
        public interface GivesX : IDonor {
            override func IDonor.Give(): String = "GivesX"
            override var IDonor.Gift: String get() = "GivesX"
        }

        """;

    private const string Own = """{ override func Give(): String = "own"; override let Gift: String = "own" }""";

    /// <summary>
    /// The class must implement the members itself, in both forms of the override, and the notes say how.
    /// </summary>
    [Theory]
    [InlineData("Donor", "'Donor.Give()' may return null", "'Donor.Gift' may be null")]
    [InlineData("LooseDonor", "'LooseDonor.Give()' may return null", "'LooseDonor.Gift' may be null")]
    [InlineData("Stranger", "'Stranger.Give()' may return null", "'Stranger.Gift' may be null")]
    [InlineData("RenewedDonor", "'RenewedDonor' implements 'IDonor.Give' with a method that may return null", "'RenewedDonor' implements 'IDonor.Gift' with a property that may be null")]
    [InlineData("SecretDonor", "'SecretDonor' implements 'IDonor.Give' with a method that may return null", "'SecretDonor' implements 'IDonor.Gift' with a property that may be null")]
    public void MemberThatMayBeNull_MustBeImplementedAgain(string baseClass, string method, string property)
    {
        AssertError("Gives", "Gives");
        AssertError("GivesX", "IDonor");

        void AssertError(string @interface, string owner) => AssertBoth("", $"class A : {baseClass}(), {@interface}", diagnostics =>
        {
            var diagnostic = Assert.Single(diagnostics);
            Assert.Equal($"SILK2198 'A' does not implement '{owner}.Give(): String' and '{owner}.Gift: String'", $"{diagnostic.Descriptor.Id} {diagnostic.Message}");
            Assert.Equal(
                [$"{method}; implement the member explicitly, as 'override func {owner}.Give()'", $"{property}; implement the member explicitly, as 'override let {owner}.Gift: String'"],
                diagnostic.Notes.Select(static note => note.Message));
        });
    }

    /// <summary>
    /// Only the explicit form can name a member that a generic base class implements.
    /// </summary>
    [Fact]
    public void MemberOfAGenericBaseClassThatMayBeNull_MustBeImplementedAgain() => AssertBoth("", "class A : GenericDonor(), GivesX", diagnostics =>
    {
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("'A' does not implement 'IDonor.Give(): String' and 'IDonor.Gift: String'", diagnostic.Message);
        Assert.Equal(
            [
                "'GenericDonor' implements 'IDonor.Give' with a method that may return null; implement the member explicitly, as 'override func IDonor.Give()'",
                "'GenericDonor' implements 'IDonor.Gift' with a property that may be null; implement the member explicitly, as 'override let IDonor.Gift: String'",
            ],
            diagnostic.Notes.Select(static note => note.Message));
    });

    /// <summary>
    /// The parameter of a method that also takes no null already keeps it from implementing the member, so an explicit default runs.
    /// </summary>
    [Fact]
    public Task MethodThatTakesNoNullAndMayReturnNull_IsLeftToAnExplicitDefault() => AssertRunsWithLibraryAsync(
        "public interface TagsX : ITagger { override func ITagger.Tag(text: String?): String = \"TagsX ${text ?? \"null\"}\" }",
        """
        class A : LooseTagger(), TagsX
        func Main() {
            Print((A() as ITagger).Tag(null))
            Print((A() as ITagger).Tag("a"))
        }
        """,
        """
        TagsX null
        TagsX a

        """,
        WithLibrary);

    /// <summary>
    /// With the implicit form, the class must implement the member itself.
    /// </summary>
    [Fact]
    public void MethodThatTakesNoNullAndMayReturnNull_IsNotLeftToAnImplicitDefault() => AssertBoth(
        "public interface Tags : ITagger { override func Tag(text: String?): String = \"Tags\" }",
        "class A : LooseTagger(), Tags",
        diagnostics => Assert.Equal(
            ["SILK2198 'A' does not implement 'Tags.Tag(String?): String'"],
            diagnostics.Select(static diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Message}")));

    /// <summary>
    /// What the notes say compiles, and no null is left.
    /// </summary>
    [Theory]
    [InlineData("GenericDonor")]
    [InlineData("Donor")]
    [InlineData("Stranger")]
    [InlineData("RenewedDonor")]
    [InlineData("SecretDonor")]
    public Task MembersOfTheNotes_Compile(string baseClass) => AssertRunsWithLibraryAsync(
        Interfaces,
        $$"""
        class A : {{baseClass}}(), Gives { override func Gives.Give(): String = "own"; override let Gives.Gift: String = "own" }
        class AX : {{baseClass}}(), GivesX { override func IDonor.Give(): String = "own"; override let IDonor.Gift: String = "own" }
        func Main() {
            Print(Donors.Read(A()))
            Print(Donors.Read(AX()))
        }
        """,
        """
        own own
        own own

        """,
        WithLibrary);

    /// <summary>
    /// The error is at the first class that has both the C# class and the interface of Silk and that is not abstract.
    /// </summary>
    [Theory]
    [InlineData("public open class H : Donor(), IDonor", "class A : H(), GivesX", "IDonor")]
    [InlineData("public abstract class H : Donor(), GivesX", "class A : H()", "IDonor")]
    [InlineData("public open class H : SecretDonor()", "class A : H(), GivesX", "IDonor")]
    [InlineData("public interface N { func Give(): String; let Gift: String }\npublic interface J : N, IDonor { override func Give(): String = \"j\"; override var Gift: String get() = \"j\" }", "class A : Donor(), J", "J")]
    public void ClassBelowTheOneOfCSharp_IsReported(string library, string program, string owner) => AssertBoth(library, program, diagnostics
        => Assert.Equal(
            [$"SILK2198 'A' does not implement '{owner}.Give(): String' and '{owner}.Gift: String'"],
            diagnostics.Select(static diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Message}")));

    [Theory]
    [InlineData("Store")]
    [InlineData("HalfStore")]
    public void PropertyWithASetterThatMayBeNull_MustBeImplementedAgain(string baseClass) => AssertBoth(
        "public interface StoresX : IStore { override var IStore.Item: String get() = \"StoresX\" set(value) { } }",
        $"class A : {baseClass}(), StoresX",
        diagnostics => Assert.Equal(["'A' does not implement 'IStore.Item: String'"], diagnostics.Select(static diagnostic => diagnostic.Message)));

    /// <summary>
    /// Members of Silk that are never null replace those of C#, and what is never null in C# comes before the default, also if an
    /// explicit implementation only says so. Without an interface of Silk that overrides them, everything stays.
    /// </summary>
    [Fact]
    public Task MemberThatIsNeverNull_ImplementsTheInterface() => AssertRunsWithLibraryAsync(
        $$"""
        {{Interfaces}}
        public open class Heir : Donor() {{Own}}
        public abstract class Between : Donor(), GivesX
        public open class Replacing : SecretDonor(), IDonor {
            override func IDonor.Give(): String = "Replacing"
            override let IDonor.Gift: String = "Replacing"
        }
        """,
        $$"""
        class A : Donor(), GivesX {{Own}}
        class B : Heir(), GivesX
        class C : Between() {{Own}}
        class D : Replacing(), GivesX
        class E : Replacing(), Gives
        class F : SureDonor(), GivesX
        class G : BoastingDonor(), GivesX
        class H : Donor(), IDonor
        struct I(let X: Int) : GivesX
        func Main() {
            Print(Donors.Read(A()))
            Print(Donors.Read(B()))
            Print(Donors.Read(C()))
            Print(Donors.Read(D()))
            Print(Donors.Read(E()))
            Print(Donors.Read(F()))
            Print(Donors.Read(G()))
            Print(Donors.Read(H()))
            Print(Donors.Read(I(1)))
        }
        """,
        """
        own own
        own own
        own own
        Replacing Replacing
        Replacing Replacing
        SureDonor SureDonor
        null null
        null null
        GivesX GivesX

        """,
        WithLibrary);

    /// <summary>
    /// Checks the errors of <paramref name="program"/> with <paramref name="library"/> in the same program and in a compiled one.
    /// </summary>
    private static void AssertBoth(string library, string program, Action<IReadOnlyList<Diagnostic>> check)
    {
        library = $"import System\n{Interfaces}{library}\n";
        Check($"{library}{program}\nfunc Main() {{ }}", WithLibrary);
        using var compiled = new SilkLibrary("Lib", $"{library}func Main() {{ }}", WithLibrary);
        Check($"import System\n{program}\nfunc Main() {{ }}", compiled.Options);

        void Check(string source, CompilationOptions options) => check([.. CompileWithErrors(source, options).Diagnostics]);
    }
}
