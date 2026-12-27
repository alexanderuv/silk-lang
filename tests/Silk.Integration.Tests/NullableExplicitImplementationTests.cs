using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Explicit implementations of C# that may be null where the C# interface never is, and an interface of Silk that overrides the
/// member (the last point of rule 4.10.3).
/// </summary>
public sealed class NullableExplicitImplementationTests
{
    internal const string Interfaces = """
        public interface Gives : IDonor {
            override func Give(): String = "Gives"
            override var Gift: String get() = "Gives"
        }
        public interface GivesX : IDonor {
            override func IDonor.Give(): String = "GivesX"
            override var IDonor.Gift: String get() = "GivesX"
        }
        public interface Must : IDonor {
            override func Give(): String
            override let Gift: String
        }
        public interface Stores : IStore {
            var Kept: String
                get() = "Stores"
                set(value) { Print(value.Length) }
            override var Item: String
                get() = Kept
                set(value) { Kept = value }
        }
        public interface StoresX : IStore {
            override var IStore.Item: String
                get() = "StoresX"
                set(value) { Print(value.Length) }
        }

        """;

    internal const string Own = """{ override func Give(): String = "own"; override let Gift: String = "own" }""";

    /// <summary>
    /// An explicit implementation comes before the default, but may be null, so the class must implement the members itself. The
    /// note says how.
    /// </summary>
    [Theory]
    [InlineData("Gives", "Gives")]
    [InlineData("GivesX", "IDonor")]
    [InlineData("Must", "Must")]
    public void ExplicitImplementationThatMayBeNull_MustBeReplaced(string @interface, string owner) => AssertBoth(
        $"class A : SecretDonor(), {@interface}",
        diagnostics =>
        {
            var diagnostic = Assert.Single(diagnostics);
            Assert.Equal(
                $"SILK2198 'A' does not implement '{owner}.Give(): String' and '{owner}.Gift: String'",
                $"{diagnostic.Descriptor.Id} {diagnostic.Message}");
            Assert.Equal(
                [
                    $"'SecretDonor' implements 'IDonor.Give' explicitly, but may return null; implement the member explicitly, as 'override func {owner}.Give()'",
                    $"'SecretDonor' implements 'IDonor.Gift' explicitly, but may be null; implement the member explicitly, as 'override let {owner}.Gift: String'",
                ],
                diagnostic.Notes.Select(static note => note.Message));
        });

    /// <summary>
    /// What the notes of that error say compiles, and no null is left.
    /// </summary>
    [Theory]
    [InlineData("Gives", "Gives")]
    [InlineData("GivesX", "IDonor")]
    [InlineData("Must", "Must")]
    public Task WayOutOfThatError_Compiles(string @interface, string owner) => AssertRunsWithLibraryAsync(
        Interfaces,
        $$"""
        class A : SecretDonor(), {{@interface}} {
            override func {{owner}}.Give(): String = "own"
            override let {{owner}}.Gift: String = "own"
        }
        func Main() { Print(Donors.Read(A())) }
        """,
        """
        own own

        """,
        WithLibrary);

    /// <summary>
    /// The accessors of a property are not split: one that is explicit comes before the default with the other.
    /// </summary>
    [Fact]
    public void PropertyWithOneExplicitAccessor_ThatMayBeNull_MustBeReplaced() => AssertBoth(
        "class A : HalfStore(), Stores\nclass AX : HalfStore(), StoresX",
        diagnostics => Assert.Equal(
            ["SILK2198 'A' does not implement 'Stores.Item: String'", "SILK2198 'AX' does not implement 'IStore.Item: String'"],
            diagnostics.Select(static diagnostic => $"{diagnostic.Descriptor.Id} {diagnostic.Message}")));

    /// <summary>
    /// What a class of Silk above has instead of the explicit implementation of C# counts, and so does a property whose accessors
    /// both fit through the interface.
    /// </summary>
    [Fact]
    public Task ExplicitImplementation_ThatSilkReplacesOrThatFits_Stays() => AssertRunsWithLibraryAsync(
        $$"""
        {{Interfaces}}
        public interface Opens : IOpenStore { override var Item: String? get() = "Opens" set(value) { } }
        public open class Replacing : SecretDonor(), IDonor {
            override func IDonor.Give(): String = "Replacing"
            override let IDonor.Gift: String = "Replacing"
        }
        public open class Listing : SecretDonor(), IDonor {{Own}}
        """,
        """
        class A : Replacing(), Gives
        class M : Replacing(), Must
        class B : Listing(), Gives
        class C : HalfOpenStore(), Opens
        func Main() {
            Print(Donors.Read(A()))
            Print(Donors.Read(M()))
            Print(Donors.Read(B()))
            let store: IOpenStore = C()
            store.Item = null
            Print(store.Item ?? "null")
        }
        """,
        """
        Replacing Replacing
        Replacing Replacing
        own own
        HalfOpenStore

        """,
        WithLibrary);

    /// <summary>
    /// One that says it is never null counts as such, whatever it calls. Without an interface of Silk, everything stays.
    /// </summary>
    [Fact]
    public Task ExplicitImplementation_ThatSaysItIsNeverNull_ComesBeforeTheDefault() => AssertRunsWithLibraryAsync(
        Interfaces,
        """
        class Sure : SecretSureDonor(), Gives
        class SureX : SecretSureDonor(), GivesX
        class Boasting : BoastingDonor(), Gives
        class BoastingX : BoastingDonor(), GivesX
        class Plain : SecretDonor(), IDonor
        func Main() {
            Print(Donors.Read(Sure()))
            Print(Donors.Read(SureX()))
            Print(Donors.Read(Boasting()))
            Print(Donors.Read(BoastingX()))
            Print(Donors.Read(Plain()))
        }
        """,
        """
        SecretSureDonor SecretSureDonor
        SecretSureDonor SecretSureDonor
        null null
        null null
        null null

        """,
        WithLibrary);

    /// <summary>
    /// Compiles <paramref name="program"/> with the interfaces in the same program and in a library, and checks the errors of both.
    /// </summary>
    internal static void AssertBoth(string program, Action<IReadOnlyList<Diagnostic>> check)
    {
        const string Import = "import System\n";
        Check($"{Import}{Interfaces}{program}\nfunc Main() {{ }}", WithLibrary);
        using var library = new SilkLibrary("Lib", $"{Import}{Interfaces}func Main() {{ }}", WithLibrary);
        Check($"{Import}{program}\nfunc Main() {{ }}", library.Options);

        void Check(string source, CompilationOptions options) => check([.. CompileWithErrors(source, options).Diagnostics]);
    }
}
