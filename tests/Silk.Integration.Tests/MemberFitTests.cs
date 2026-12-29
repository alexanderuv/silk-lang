using Silk.Compiler;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Whether an inherited member fits one of an interface does not depend on which of the two comes from a library.
/// </summary>
public sealed class MemberFitTests
{
    /// <summary>What the program takes from a library.</summary>
    public enum FromLibrary
    {
        /// <summary>Nothing.</summary>
        Nothing,

        /// <summary>The interfaces.</summary>
        Interfaces,

        /// <summary>The base class.</summary>
        BaseClass,

        /// <summary>The interfaces and the base class.</summary>
        Both,

        /// <summary>The interfaces, which are in another language.</summary>
        InterfacesOfAnotherLanguage,
    }

    private const string Nullable = "public interface I { let P: String? }";

    private const string Explicit = """
        public interface I { let P: String? }
        public interface J : I {
            override var I.P: String?
                get() = "j"
        }
        """;

    private const string Var = "public open class A { var P: String = \"a\" }";

    /// <summary>A property with a setter has the type of what it implements, also as far as null is concerned.</summary>
    [Theory]
    [InlineData(FromLibrary.Nothing)]
    [InlineData(FromLibrary.Interfaces)]
    [InlineData(FromLibrary.BaseClass)]
    [InlineData(FromLibrary.Both)]
    [InlineData(FromLibrary.InterfacesOfAnotherLanguage)]
    public void InheritedVar_DoesNotImplementANullableProperty(FromLibrary from) => WithParts(Nullable, Var, from, static (options, rest) => AssertDiagnostics(
        options,
        "class D : A(), I\nfunc Main() { }" + rest,
        "SILK2225 1:16: 'D' cannot inherit both 'A.P' and 'I.P' because no return type fits both"));

    /// <summary>It is unrelated to the property then, so an interface can implement that.</summary>
    [Theory]
    [InlineData(FromLibrary.Nothing)]
    [InlineData(FromLibrary.Interfaces)]
    [InlineData(FromLibrary.BaseClass)]
    [InlineData(FromLibrary.Both)]
    public void InheritedVar_IsApartFromANullablePropertyThatIsImplemented(FromLibrary from) => WithParts(Explicit, Var, from, static (options, rest) => AssertRuns(
        "class D : A(), J\nfunc Main() { let d = D(); Print((d as I).P ?? \"null\"); Print(d.P) }" + rest, "j\na\n", options));

    [Theory]
    [InlineData(FromLibrary.Nothing, "public open class A { open var P: String = \"a\" }")]
    [InlineData(FromLibrary.Interfaces, "public open class A { open var P: String = \"a\" }")]
    [InlineData(FromLibrary.BaseClass, "public open class A { open var P: String = \"a\" }")]
    [InlineData(FromLibrary.Both, "public open class A { open var P: String = \"a\" }")]
    [InlineData(FromLibrary.Nothing, "public abstract class A { abstract var P: String }")]
    [InlineData(FromLibrary.Interfaces, "public abstract class A { abstract var P: String }")]
    [InlineData(FromLibrary.BaseClass, "public abstract class A { abstract var P: String }")]
    [InlineData(FromLibrary.Both, "public abstract class A { abstract var P: String }")]
    public void OverrideOfAVar_IsApartFromANullablePropertyThatIsImplemented(FromLibrary from, string baseClass) => WithParts(Explicit, baseClass, from, static (options, rest) => AssertRuns(
        "class D : A(), J { override var P: String = \"d\" }\nfunc Main() { let d = D(); Print((d as I).P ?? \"null\"); Print(d.P) }" + rest, "j\nd\n", options));

    /// <summary>An abstract class leaves the property to its subclasses, and the error for one says what the inherited property has instead.</summary>
    [Theory]
    [InlineData(FromLibrary.Nothing)]
    [InlineData(FromLibrary.Interfaces)]
    [InlineData(FromLibrary.BaseClass)]
    [InlineData(FromLibrary.Both)]
    [InlineData(FromLibrary.InterfacesOfAnotherLanguage)]
    public void VarInheritedByAnAbstractClass_LeavesANullablePropertyOut(FromLibrary from) => WithParts(Nullable, Var, from, static (options, rest) =>
    {
        var source = "abstract class M : A(), I\nclass D : M()\nfunc Main() { }" + rest;
        AssertDiagnostics(options, source, "SILK2198 2:7: 'D' does not implement 'I.P: String?'");
        Assert.Contains(Assert.Single(CompileWithErrors(source, options).Diagnostics).Notes, static note => note.Message == "'A.P' is of type 'String'");
    });

    /// <summary>
    /// The error for an inherited property says what its type is instead, also where an accessor is what is missing. Where only an
    /// attribute of the setter differs, that would say what the error says already.
    /// </summary>
    [Theory]
    [InlineData("class C : StrictSink(), I\ninterface I { let Slot: String }", "'C' does not implement 'I.Slot: String'", "'StrictSink.Slot' is of type 'String?'")]
    [InlineData("class C : UnusableText(), I\ninterface I { var Name: String? }", "'C' does not implement 'I.Name: String?'", "'UnusableText.Name' is of type 'String'")]
    [InlineData("class C : FullSlot(), ILenientTextSlot", "'C' does not implement 'ILenientTextSlot.Slot: String'")]
    public void InheritedPropertyThatDoesNotFit_IsNamedWithAnotherType(string declarations, string error, params string[] notes)
    {
        var diagnostic = Assert.Single(CompileWithErrors($"import System\n{declarations}\nfunc Main() {{ }}", TestReferences.WithLibrary).Diagnostics);
        Assert.Equal(error, diagnostic.Message);
        Assert.Equal(notes, diagnostic.Notes.Select(static note => note.Message));
    }

    /// <summary>
    /// The value of a C# property may be null where its interface says nothing about that, whether a class declares the property
    /// that should implement it or inherits it.
    /// </summary>
    [Theory]
    [InlineData("class D : A(), IUnmarkedPlayer", "SILK2225 2:16: 'D' cannot inherit both 'A.Track' and 'IUnmarkedPlayer.Track' because no return type fits both")]
    [InlineData(
        "class D : IUnmarkedPlayer { override var Track: String = \"d\"; override func Play() = \"d\" }",
        "SILK2210 2:49: Property 'Track' must have type 'String?' like 'IUnmarkedPlayer.Track', because it has a setter")]
    public void Var_DoesNotImplementAPropertyThatSaysNothingAboutNull(string declaration, string error) => AssertDiagnostics(
        TestReferences.WithLibrary,
        $$"""{{"import System\n"}}{{declaration}}{{"\n"}}open class A { var Track: String = "a"; func Play() = "a" }{{"\n"}}func Main() { }""",
        error);

    /// <summary>
    /// A property in C# whose setter takes no null implements a nullable one in C#. An override in Silk does so only where the C# class
    /// has the interface, because it then overrides what implements that.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OverrideOfAPropertyOfAnotherLanguage_ImplementsWhatThatDoes(bool isInLibrary)
    {
        const string Import = "import System\n";
        const string Library = """
            public interface J : IQuietRadio { override let Track: String? }
            public open class OfImplementation : OpenQuietSound() { override var Track: String = "track" }
            public open class OfUnrelated : FullSlot() { override var Slot: String = "slot" }
            """;
        const string Main = "\nfunc Main() { }";
        using var library = isInLibrary ? new SilkLibrary("Library", $"{Import}{Library}{Main}", TestReferences.WithLibrary) : null;
        var options = library?.Options ?? TestReferences.WithLibrary;
        var rest = isInLibrary ? "" : $"\n{Library}";

        AssertRuns(
            $$"""{{Import}}class A : OfImplementation(), IQuietRadio{{"\n"}}func Main() { Print((A() as IQuietRadio).Track ?? "null") }{{rest}}""", "track\n", options);
        AssertDiagnostics(
            options,
            $"{Import}class B : OfImplementation(), J\nclass C : OfUnrelated(), IGappedTextSource{Main}{rest}",
            "SILK2225 2:31: 'B' cannot inherit both 'OfImplementation.Track' and 'J.Track' because no return type fits both",
            "SILK2225 3:26: 'C' cannot inherit both 'OfUnrelated.Slot' and 'IGappedTextSource.Slot' because no return type fits both");
    }

    private static void AssertRuns(string source, string output, CompilationOptions options) => AssertRunsAsync(source, output, options).GetAwaiter().GetResult();

    /// <summary>
    /// Compiles what is <paramref name="from"/> a library, and passes the options that reference it to <paramref name="assert"/>, with the
    /// parts that the program declares itself.
    /// </summary>
    private static void WithParts(string interfaces, string baseClass, FromLibrary from, Action<CompilationOptions, string> assert)
    {
        const string Main = "\nfunc Main() { }";
        using var ofInterfaces = from switch
        {
            FromLibrary.Interfaces or FromLibrary.Both => new SilkLibrary("Interfaces", interfaces + Main),
            FromLibrary.InterfacesOfAnotherLanguage => SilkLibrary.OfAnotherLanguage("Interfaces", interfaces + Main),
            _ => null,
        };
        using var ofBaseClass = from is FromLibrary.BaseClass or FromLibrary.Both ? new SilkLibrary("Base", baseClass + Main, ofInterfaces?.Options) : null;
        assert(
            ofBaseClass?.Options ?? ofInterfaces?.Options ?? CompilationOptions.Default,
            $"{(ofInterfaces is null ? $"\n{interfaces}" : "")}{(ofBaseClass is null ? $"\n{baseClass}" : "")}");
    }
}
