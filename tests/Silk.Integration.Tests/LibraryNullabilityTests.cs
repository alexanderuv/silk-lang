using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// A program sees the types of a Silk library with the <c>?</c> that they were declared with, as if both were one program
/// (section 10.6).
/// </summary>
public sealed class LibraryNullabilityTests
{
    private const string Kennel = """
        public interface Finder { func Find(name: String?): String?; var Last: String?; func Sure(): String }
        public abstract class Leaves : Finder
        public open class Dog(let Name: String, var Owner: String? = null) {
            public open func Call(to: String?, by: String = "by"): String? = to
            public open let Tag: String? = null
            public func Need(text: String): String = text
            public func Echo(value: Any?): Any? = value
            public func Is(text: String): String = "String"
            public func Is(other: Any?): String = "Any?"
            public func Unmarked() = Legacy.Nothing()
            public func Items() = Legacy.Items()
            public open func Parts() = Person().Parts()
            public open func Split() = "a b".Split(' ')
        }
        public open class Lost { public func Find(name: String?): String? = name; public var Last: String? = null; public func Sure(): String = "sure" }
        public struct Label(var Text: String?, let Code: String, let N: Int? = null)
        """;

    [Fact]
    public Task ValuesThatMayBeNull_AreUsedAsDeclared() => AssertRunsWithLibraryAsync(
        Kennel,
        """
        func Main() {
            let dog = Dog("Rex")
            let called = dog.Call("Bo")
            if called != null { Print(called.Length) }
            Print("${dog.Call(null)?.Length ?? 0} ${dog.Owner ?? "none"} ${dog.Tag} ${dog.Name.Length}")
            dog.Owner = "Ann"
            Print(dog.Owner!!.Length)
            dog.Owner = null
            Print("${dog.Owner == null} ${dog.Need("a").Length} ${dog.Echo(null) ?? "nothing"}")
            let text: String? = "a"
            Print("${dog.Is("a")} ${dog.Is(text)} ${dog.Is(null)} ${dog.Parts()[1] ?? "no part"}")
            var label = Label(null, "c")
            Print("${label.Text ?? "-"} ${label.N ?? 7} ${label.Equals(null)} $label")
            label.Text = "t"
            Print("${label.Text?.Length} ${label == Label("t", "c")}")
        }
        """,
        """
        2
        0 none null 3
        3
        true 1 nothing
        String Any? Any? no part
        - 7 false Label(Text=null, Code=c, N=null)
        1 true

        """,
        WithLibrary);

    [Fact]
    public Task MembersThatMayBeNull_AreOverriddenAndImplemented() => AssertRunsWithLibraryAsync(
        Kennel,
        """
        class Pup : Dog("Pup", "Ann") {
            override func Call(to: String?, by: String): String? = to ?? by
            override let Tag: String? = "tag"
            override func Parts() = Person().Nicknames
            override func Split() = "x y z".Split(' ')
        }
        class Own : Finder {
            override func Find(name: String?): String? = name
            override var Last: String? = null
            override func Sure(): String = "own"
        }
        class Leaf : Leaves() { override func Find(name: String?): String? = name; override var Last: String? = null; override func Sure(): String = "leaf" }
        class Inherits : Lost(), Finder
        func Show(finder: Finder) {
            Print("${finder.Find(null) ?? "none"} ${finder.Last ?? "none"} ${finder.Sure().Length}")
            finder.Last = "last"
            Print(finder.Last)
        }
        func Main() {
            let dog: Dog = Pup()
            Print("${dog.Call(null)} ${dog.Tag} ${dog.Owner} ${dog.Parts()[0]} ${dog.Split().Length}")
            Show(Own())
            Show(Leaf())
            Show(Inherits())
        }
        """,
        """
        by tag Ann Countess 3
        none none 3
        last
        none none 4
        last
        none none 4
        last

        """,
        WithLibrary);

    [Theory]
    [InlineData("let a: String = Dog(\"a\").Call(\"b\")", "SILK2009 3:17: Cannot convert type 'String?' to 'String'")]
    [InlineData("let a = Dog(\"a\").Need(null)", "SILK2353 3:23: 'null' cannot be converted to 'String'; only a nullable type can hold it")]
    [InlineData("let a = Dog(null)", "SILK2353 3:13: 'null' cannot be converted to 'String'; only a nullable type can hold it")]
    [InlineData(
        "let a = Dog(\"a\").Owner.Length",
        "SILK2351 3:24: Cannot use 'Length' on a value of type 'String?' because it may be null; use '?.', '!!' or check for null first")]
    [InlineData("let a: String = Dog(\"a\").Parts()[0]", "SILK2009 3:17: Cannot convert type 'String?' to 'String'")]
    public void ValueThatMayBeNull_IsAnErrorWhereNullIsNotAllowed(string statement, string expected)
        => AssertFailsWithLibrary(Kennel, $"func Main() {{\n{statement}\n}}", expected);

    [Theory]
    [InlineData(
        "class C : Dog(\"c\") { override func Call(to: String, by: String): String? = to }",
        "SILK2125 2:36: 'Call(String, String)' overrides nothing; 'Dog' declares 'Call(String?, String)'")]
    [InlineData(
        "abstract class C : Finder { override func Sure(): String? = null }",
        "SILK2126 2:51: 'Sure' returns 'String?', but 'Finder.Sure' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    public void OverrideWithOtherNulls_IsAnError(string program, string expected)
        => AssertFailsWithLibrary(Kennel, $"{program}\nfunc Main() {{ }}", expected);

    /// <summary>
    /// A type that the library infers from a .NET value about which nothing is said has no <c>?</c>, but a test of it may fail
    /// (rule 7.16).
    /// </summary>
    [Fact]
    public Task InferredPlatformType_StaysOne() => AssertRunsWithLibraryAsync(
        Kennel,
        """
        func Main() {
            let dog = Dog("Rex")
            let text: String? = dog.Unmarked()
            Print("${dog.Unmarked() is String} ${dog.Items()[1] is String} ${text ?? "null"}")
        }
        """,
        "false false null\n",
        WithLibrary);

    /// <summary>
    /// A member of a library interface with such a type has no <c>?</c> either, so one that may be null does not implement it.
    /// </summary>
    [Theory]
    [InlineData("class C : OpenSilence(), Plays")]
    [InlineData("class C : UnmarkedPlayer(), Plays")]
    [InlineData("class C : OpenSilence(), Overrides")]
    public void MemberThatMayBeNull_DoesNotImplementOneWithAnInferredPlatformType(string program)
        => AssertFailsWithLibrary(
            """
            public interface Plays { func Play() = Legacy.Something() }
            public interface Overrides : IUnmarkedPlayer { override func Play() = Legacy.Something() }
            """,
            $"{program}\nfunc Main() {{ }}",
            $"SILK2198 2:7: 'C' does not implement '{program[(program.IndexOf(',') + 2)..]}.Play(): String'");

    /// <summary>
    /// A property that can be assigned has the same type as that of the interface, so that no null comes back from one that is never
    /// null (rule 4.10.3).
    /// </summary>
    [Theory]
    [InlineData("class C : Full(), IGappedTextSlot", "SILK2225 2:19: 'C' cannot inherit both 'Full.Slot' and 'IGappedTextSlot.Slot' because no return type fits both")]
    [InlineData("class C : Gapped(), ITextSlot", "SILK2225 2:21: 'C' cannot inherit both 'Gapped.Slot' and 'ITextSlot.Slot' because no return type fits both")]
    [InlineData("class C : Gapped(), ILenientTextSlot", "SILK2225 2:21: 'C' cannot inherit both 'Gapped.Slot' and 'ILenientTextSlot.Slot' because no return type fits both")]
    [InlineData("class C : Full(), GappedSlots", "SILK2198 2:7: 'C' does not implement 'GappedSlots.Slot: String?'")]
    [InlineData("class C : Gapped(), Slots", "SILK2198 2:7: 'C' does not implement 'Slots.Slot: String'")]
    [InlineData("class C : FullSlot(), GappedSlots", "SILK2198 2:7: 'C' does not implement 'GappedSlots.Slot: String?'")]
    [InlineData("class C : GappedSlot(), Slots", "SILK2198 2:7: 'C' does not implement 'Slots.Slot: String'")]
    [InlineData("class C : Full(), ITextSlot, Slots; class D : Gapped(), IGappedTextSlot, GappedSlots; class E : FullSlot(), Slots; class F : GappedSlot(), GappedSlots; class G : Below(), ILenientTextSlot")]
    public void PropertyWithASetter_NeedsTheNullsOfTheInterface(string program, params string[] expected)
    {
        const string Import = "import System\n";
        using var library = new SilkLibrary(
            "Lib",
            Import + """
            public open class Full { public open var Slot: String = "a" }
            public open class Gapped { public open var Slot: String? = null }
            public open class Below : FullSlot() { override var Slot: String = "b" }
            public interface Slots { var Slot: String }
            public interface GappedSlots { var Slot: String? }
            func Main() { }
            """,
            WithLibrary);
        if (expected is [])
            _ = CompileToBytes($"{Import}{program}\nfunc Main() {{ }}", options: library.Options);
        else
            AssertDiagnostics(library.Options, $"{Import}{program}\nfunc Main() {{ }}", expected);
    }

    private const string Players = """
        public interface Player { func Play(): String?; let Track: String? }
        public open class Hidden : Player { override func Player.Play(): String? = null; override let Player.Track: String? = null }
        public open class Calls : Player {
            override func Player.Play(): String? = Core()
            override let Player.Track: String? = null
            public open func Core(): String = "core"
        }
        public open class Public : Player { override func Play(): String? = null; override let Track: String? = null }
        public open class Unlisted { public func Play(): String? = null; public let Track: String? = null }
        public open class Bridged : Unlisted(), Player
        """;

    /// <summary>
    /// What a library class runs for the interface may be null if it was declared with a <c>?</c>, also where it only calls a
    /// method that is never null, so it implements no member that is never null (rule 4.10.3).
    /// </summary>
    [Theory]
    [InlineData("Hidden")]
    [InlineData("Calls")]
    [InlineData("Public")]
    [InlineData("Unlisted")]
    [InlineData("Bridged")]
    public void LibraryMemberThatMayBeNull_DoesNotImplementOneThatIsNot(string baseClass)
    {
        using var library = new SilkLibrary("Lib", $"{Players}\nfunc Main() {{ }}");
        AssertDiagnostics(
            library.Options,
            $"interface Strict : Player {{ override func Play(): String }}\nclass C : {baseClass}(), Strict\nfunc Main() {{ }}",
            "SILK2198 2:7: 'C' does not implement 'Strict.Play(): String'");
        AssertDiagnostics(
            library.Options,
            $"interface Strict : Player {{ override let Track: String }}\nclass C : {baseClass}(), Strict\nfunc Main() {{ }}",
            "SILK2198 2:7: 'C' does not implement 'Strict.Track: String'");
    }

    /// <summary>
    /// The class can implement the member itself, and a library member that is never null implements it. No property of Silk can say
    /// <c>[AllowNull]</c>, so one without it implements one of C# that has it.
    /// </summary>
    [Fact]
    public async Task LibraryMemberThatIsNeverNull_ImplementsOneThatIsNot()
    {
        using var library = new SilkLibrary(
            "Lib",
            $$"""
            import System
            {{Players}}
            public open class Explicit : IQuietRadio { override func IQuietRadio.Play(): String = "explicit"; override let IQuietRadio.Track: String? = null }
            public open class Full { public open var Slot: String = "a" }
            public open class Sure : IQuietRadio { override func Play(): String = "sure"; override let Track: String? = null }
            func Main() { }
            """,
            WithLibrary);
        await AssertRunsAsync("""
            import System
            interface Strict : Player { override func Play(): String }
            interface StrictRadio : IQuietRadio { override func Play(): String }
            class Own : Hidden(), Strict { override func Strict.Play(): String = "own" }
            class A : Explicit(), StrictRadio
            class B : Sure(), StrictRadio
            class D : Full(), ILenientTextSlot
            func Main() {
                let own: Strict = Own()
                let a: StrictRadio = A()
                let b: StrictRadio = B()
                let d: ILenientTextSlot = D()
                d.Slot = "z"
                Print("${own.Play()} ${a.Play()} ${b.Play()} ${a.Play().Length} ${d.Slot}")
            }
            """, "own explicit sure 8 z\n", library.Options);
    }

    /// <summary>
    /// A C# member that may be null implements that of a library interface which may be null too, also if only its type argument
    /// says so.
    /// </summary>
    [Fact]
    public async Task MemberOfDotNetThatMayBeNull_ImplementsOneOfALibraryThatMayBe()
    {
        using var library = new SilkLibrary(
            "Lib", "public interface Firsts { func First(): String? }\npublic interface Plays { func Play(): String? }\nfunc Main() { }");
        await AssertRunsAsync("""
            import System
            class K : GappedFeed(), Firsts
            class L : Humming(), Plays
            func Main() {
                let k: Firsts = K()
                let l: Plays = L()
                Print("${k.First() ?? "none"} ${l.Play()}")
            }
            """, "none Humming.Play\n", WithLibrary with { ReferencePaths = [.. WithLibrary.ReferencePaths, .. library.Options.ReferencePaths] });
    }

    /// <summary>
    /// Asserts that <paramref name="program"/>, which starts in line 2, has exactly the error <paramref name="expected"/> with
    /// <paramref name="library"/> as an assembly, and in one program with it.
    /// </summary>
    private static void AssertFailsWithLibrary(string library, string program, string expected)
    {
        AssertDiagnostics(WithLibrary, $"import System\n{program}\n{library}", expected);
        using var compiled = new SilkLibrary("Lib", $"import System\n{library}\nfunc Main() {{ }}", WithLibrary);
        AssertDiagnostics(compiled.Options, $"import System\n{program}", expected);
    }
}
