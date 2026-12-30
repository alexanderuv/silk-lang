using Silk.Compiler.Diagnostics;
using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Overloads whose parameter types differ in whether a value type is nullable, and methods that are one although a reference type
/// is.
/// </summary>
public sealed class NullableOverloadTests
{
    [Fact]
    public Task ValueType_WithAndWithoutNull_IsTwoOverloads() => AssertRunsAsync("""
        struct Point(let X: Int)
        func F(n: Int) = "Int"
        func F(n: Int?) = "Int?"
        func G(p: Point?) = "Point?"
        func G(p: Point) = "Point"
        class Box(let Text: String) {
            init(n: Int) : self("Int") { }
            init(n: Int?) : self("Int?") { }
            func Put(n: Int, unit: String = "") = "Int$unit"
            func Put(n: Int?, unit: String? = null) = "Int?$unit"
        }
        func Main() {
            let none: Int? = null
            let some: Int? = 1
            let one = 1
            Print("${F(1)} ${F(one)} ${F(null)} ${F(none)} ${F(some)}")
            Print("${F(one > 0 ? 1 : 2)} ${F(one > 0 ? 1 : null)} ${F(one > 0 ? one : some)} ${F(some ?? 2)}")
            Print("${G(Point(1))} ${G(null)} ${G(one > 0 ? Point(1) : null)}")
            Print("${Box(1).Text} ${Box(null).Text} ${Box(some).Text}")
            let box = Box("a")
            Print("${box.Put(1)} ${box.Put(null)} ${box.Put(1, " kg")} ${box.Put(1, null)} ${box.Put(unit: " g", n: some)}")
            Print("${F(some!!)} ${F(some)} ${box.Put(some)}")
        }
        """, """
        Int Int Int? Int? Int?
        Int Int? Int? Int
        Point Point? Point?
        Int Int? Int?
        Int Int?null Int kg Int?null Int? g
        Int Int Int

        """);

    [Fact]
    public Task Null_ChoosesTheMostSpecificOverloadThatTakesIt() => AssertRunsAsync("""
        interface Shape
        open class Square : Shape
        func F(s: Any?) = "Any?"
        func F(s: String?) = "String?"
        func G(s: Shape?) = "Shape?"
        func G(s: Square?) = "Square?"
        func H(s: String) = "String"
        func H(n: Int?) = "Int?"
        func K(s: String?) = "String?"
        func K(n: Int?) = "Int?"
        func Test(any: Any?, text: String?) {
            Print("${F(any)} ${F(text)}")
            if any is String { Print(F(any)) }
        }
        func Main() {
            Print("${F(null)} ${F("a")} ${F(1)} ${F(true ? "a" : null)} ${F(true ? 1 : null)} ${F(null as Any?)}")
            Print("${G(null)} ${G(Square())} ${H(null)} ${K(null as String?)} ${K(1)} ${K("a")}")
            Test("a", "b")
        }
        """, """
        String? String? Any? String? Any? Any?
        Square? Square? Int? String? Int? String?
        Any? String?
        String?

        """);

    [Fact]
    public Task DotNetOverloads_AreChosenInTheSameWay() => AssertRunsAsync("""
        func Main() {
            let some: Int? = 1
            Print("${NullPicker.Pick(1)} ${NullPicker.Pick(null)} ${NullPicker.Pick(some)} ${NullPicker.Pick(some!!)}")
            Print("${NullPicker.Show(null)} ${NullPicker.Show("a")} ${NullPicker.Show(1)} ${NullPicker.Show(some)}")
            Print("${NullPicker.Either(null as String?)} ${NullPicker.Either(some)} ${NullPicker.Sure(null)} ${NullPicker.Sure("a")}")
        }
        """, """
        int int? int? int
        string? string? object? object?
        string? int? int? string

        """, WithLibrary);

    /// <summary>
    /// <c>Dog?</c> does not convert to <c>Animal</c>, but an argument that is not null is closer to it.
    /// </summary>
    [Fact]
    public Task NullableType_IsCloserThanASupertypeOfItsUnderlyingType() => AssertRunsAsync("""
        open class Animal
        class Dog : Animal()
        func F(d: Dog?): String = "Dog?"
        func F(a: Animal): String = "Animal"
        func G(n: Int?): String = "Int?"
        func G(x: Any): String = "Any"
        func Main() { Print("${F(Dog())} ${F(Animal())} ${F(null)} ${G(1)} ${G("a")} ${G(null)}") }
        """, "Dog? Animal Dog? Int? Any Int?\n");

    private const string Pets = """
        interface Named
        interface Pet
        interface BigPet : Pet
        open class Animal
        open class Dog : Animal(), Pet
        class Puppy : Dog(), BigPet
        class Cat : Animal(), Pet
        struct Point(let X: Int) : Named

        """;

    /// <summary>Everything that has overloads and every kind of argument uses the same comparison.</summary>
    [Fact]
    public Task CloserNullableType_IsChosenInEveryCall() => AssertRunsAsync($$"""
        {{Pets}}
        func F(d: Dog?): String = "Dog?"
        func F(a: Animal): String = "Animal"
        func P(p: Point?): String = "Point?"
        func P(n: Named): String = "Named"
        func N(n: Long?): String = "Long?"
        func N(n: Any): String = "Any"
        func I(n: UInt8?): String = "UInt8?"
        func I(c: IComparable): String = "IComparable"
        open class Box(let Text: String) {
            init(d: Dog?) : self("Dog?") { }
            init(a: Any) : self("Any") { }
            func Put(d: Dog?, n: Int?): String = "Dog? Int?"
            func Put(a: Animal, n: Any): String = "Animal Any"
        }
        class DogBox : Box { init() : super(Puppy()) { } }
        interface Keeper { func Keep(d: Dog?): String = "Dog?" }
        interface Taker { func Keep(p: Pet): String = "Pet" }
        class Home : Keeper, Taker
        func Main() {
            let yes = DateTime.Now.Year > 1
            let dog = Dog()
            let some: Dog? = dog
            let animal: Animal = Puppy()
            let one = 1
            Print("${F(dog)} ${F(Puppy())} ${F(some)} ${F(yes ? dog : null)} ${F(yes ? dog : Puppy())} ${F(yes ? dog : Cat())}")
            Print("${F(some ?? dog)} ${F(some!!)} ${F(some)} ${F(animal)} ${animal is Dog ? F(animal) : ""} ${F(Cat())}")
            Print("${P(Point(1))} ${P(Point(1) as Named)} ${P(null)}")
            Print("${N(1)} ${N(one)} ${N(2L)} ${N(2.5)} ${I(1)} ${I(one)} ${I(yes ? 1 : 2)}")
            Print("${Box(dog).Text} ${Box(1).Text} ${DogBox().Text}")
            Print("${Box(1).Put(dog, 1)} ${Box(1).Put(n: 1, d: dog)} ${Box(1).Put(Cat(), 1)} ${Home().Keep(dog)} ${Home().Keep(Cat())}")
        }
        """, """
        Dog? Dog? Dog? Dog? Dog? Animal
        Dog? Dog? Dog? Animal Dog? Animal
        Point? Named Point?
        Long? Long? Long? Any UInt8? IComparable UInt8?
        Dog? Any Dog?
        Dog? Int? Dog? Int? Animal Any Dog? Pet

        """);

    /// <summary>
    /// A call that the other rules decide keeps its overload, also where C# finds it ambiguous or prefers the nullable type
    /// before it looks at defaults.
    /// </summary>
    [Fact]
    public Task CallThatIsNotAmbiguous_IgnoresTheUnderlyingType() => AssertRunsAsync($$"""
        {{Pets}}
        func F(d: Dog?, x: Any): String = "Dog? Any"
        func F(a: Animal, n: Int): String = "Animal Int"
        func G(d: Dog?, n: Int = 0): String = "Dog?"
        func G(a: Animal): String = "Animal"
        func H(d: Dog?, n: Int = 0): String = "Dog?"
        func H(a: Animal, n: Int = 0, m: Int = 0): String = "Animal"
        func K(d: Dog?): String = "Dog?"
        func K(a: Animal): String = "Animal"
        func K(d: Dog?, n: Int = 0): String = "Dog? with a default"
        func L(d: Dog?, n: Int = 0): String = "Dog?"
        func L(a: Animal): String = "Animal"
        func L(p: Pet): String = "Pet"
        func M(d: Dog?, a: Animal, n: Int = 0): String = "with a default"
        func M(a: Animal, d: Dog?): String = "without one"
        func M(a: Animal, b: Animal): String = "Animals"
        func Main() { Print("${F(Dog(), 1)}, ${F(Dog(), "a")}, ${G(Dog())}, ${G(Dog(), 1)}, ${H(Dog())}, ${K(Dog())}, ${L(Dog())}, ${M(Dog(), Dog())}") }
        """, "Animal Int, Dog? Any, Animal, Dog?, Dog?, Dog?, Dog?, without one\n");

    /// <summary>What a .NET member takes counts as nullable, so its type is closer than a supertype in a member of Silk.</summary>
    [Fact]
    public Task DotNetMemberBesideOneOfSilk_IsComparedInTheSameWay() => AssertRunsAsync("""
        import System.Globalization
        interface Texted { func ToString(format: String?, provider: Any): String = "Any" }
        class Text : IFormattable, Texted { override func ToString(format: String?, provider: IFormatProvider?): String = "IFormatProvider?" }
        func Main() { Print("${Text().ToString("", CultureInfo.InvariantCulture)} ${Text().ToString("", 1)}") }
        """, "IFormatProvider? Any\n");

    [Theory]
    [InlineData("func F(d: Dog?, a: Animal) { }; func F(a: Animal, d: Dog?) { }", "F(Dog(), Dog())", 2)]
    [InlineData("func F(d: Dog?) { }; func F(b: BigPet) { }; func F(a: Animal) { }", "F(Puppy())", 2)]
    [InlineData("func F(n: Int?) { }; func F(d: Double) { }", "F(1)", 2)]
    [InlineData("func F(n: Int?) { }; func F(d: Double) { }; func F(x: Any) { }", "F(1)", 2)]
    // The third is more specific than the second and that than the first, but not the third than the first. The last is not tied.
    [InlineData("func F(x: Any, b: BigPet) { }; func F(n: Int?, a: Animal?) { }; func F(n: Int, p: Pet) { }; func F(x: Any?, y: Any?) { }", "F(1, Puppy())", 2)]
    // Each of the first three is more specific than the next, and the third than the first. The last is not tied.
    [InlineData("func F(a: Animal, b: BigPet?, p: Pet) { }; func F(b: BigPet?, p: Pet, a: Animal) { }; func F(p: Pet, a: Animal, b: BigPet?) { }; func F(x: Any?, y: Any?, z: Any?) { }", "F(Puppy(), Puppy(), Puppy())", 3)]
    public void OverloadsOfWhichNoneIsTheClosest_AreAmbiguous(string functions, string call, int count) => AssertDiagnostics(
        $"func Main() {{ {call} }}\n{functions.Replace("; ", "\n", StringComparison.Ordinal)}\n{Pets}",
        $"SILK2056 1:15: The call to 'F' is ambiguous between {count} overloads");

    [Fact]
    public void Null_ForUnrelatedTypes_IsAmbiguous() => AssertDiagnostics(
        WithLibrary,
        """
        func F(s: String?) { }
        func F(n: Int?) { }
        func Main() {
            F(null)
            NullPicker.Either(null)
        }
        """,
        "SILK2056 4:5: The call to 'F' is ambiguous between 2 overloads",
        "SILK2056 5:16: The call to 'NullPicker.Either' is ambiguous between 2 overloads");

    [Fact]
    public void Null_WhereNoOverloadTakesIt_IsAnError() => AssertDiagnostics(
        """
        func F(s: String) { }
        func F(n: Int) { }
        func Main() { F(null) }
        """,
        "SILK2055 3:15: No overload of 'F' accepts these arguments");

    /// <summary>
    /// The <c>?</c> of a reference type makes no other member. One agrees about null with every member for which it runs, whether the
    /// program, a library or C# declares that.
    /// </summary>
    [Theory]
    [InlineData("public interface Log { func Write(text: String?): String }", "class A : Log { override func Write(text: String): String = text }", "SILK2376 1:43: Parameter 'text' must accept null like that of 'Log.Write'")]
    [InlineData("public open class Own : LenientTagger() { override func Tag(text: String?): String = \"\" }", "class A : Own() { override func Tag(text: String): String = text }", "SILK2376 1:43: Parameter 'text' must accept null like that of 'Own.Tag'")]
    // C# only warns about a method that takes no null for an interface that does.
    [InlineData("", "class A : Filer() { override func File(name: String, number: Int): String = name }", "SILK2376 1:46: Parameter 'name' must accept null like that of 'IFiler.File'")]
    [InlineData("", "class A : RelayingFiler() { override func File(name: String, number: Int): String = name }", "SILK2376 1:54: Parameter 'name' must accept null like that of 'IFiler.File'")]
    [InlineData("", "class A : RelayingFiler() { override var Name: String = \"\" }", "SILK2126 1:48: 'Name' returns 'String', but 'IFiler.Name' returns 'String?'; a property with a setter has the same type")]
    [InlineData("", "class A : LooseFiler() { override func Store(text: String): String = text }", "SILK2376 1:52: Parameter 'text' must accept null like that of 'ILooseFiler.Store'")]
    [InlineData("public open class Settled : Tagger(), ITagger", "class A : Settled() { override func Tag(text: String): String = text }", "SILK2376 1:47: Parameter 'text' must accept null like that of 'ITagger.Tag'")]
    [InlineData("public abstract class Lists : LabelMaker(), ILabeler", "class A : Lists() { override func Label(text: String): String = text }", "SILK2376 1:47: Parameter 'text' must accept null like that of 'ILabeler.Label'")]
    [InlineData("", "class A : Filer() { override func Give(): String? = null }", "SILK2126 1:43: 'Give' returns 'String?', but 'IFiler.Give' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("public open class Own : Tagger() { override func Tag(text: String): String = text }", "class A : Own(), ITagger", "SILK2198 1:7: 'A' does not implement 'ITagger.Tag(String?): String'")]
    // .NET takes a public method of a class that lists the interface before an explicit one of its base class.
    [InlineData("", "class A : CarefulFiler(), IFiler { override func File(name: String, number: Int): String = name }", "SILK2376 1:61: Parameter 'name' must accept null like that of 'IFiler.File'")]
    [InlineData("", "class A : HiddenFiler(), IFiler { override func File(name: String, number: Int): String = name }", "SILK2376 1:60: Parameter 'name' must accept null like that of 'IFiler.File'")]
    [InlineData("public open class Lists : CarefulFiler(), IFiler", "class A : Lists() { override func File(name: String, number: Int): String = name }", "SILK2376 1:46: Parameter 'name' must accept null like that of 'IFiler.File'")]
    [InlineData("public open class Lists : CarefulFiler(), IFiler", "class A : Lists() { override var Name: String = \"\" }", "SILK2126 1:40: 'Name' returns 'String', but 'IFiler.Name' returns 'String?'; a property with a setter has the same type")]
    [InlineData("public open class Lists : CarefulFiler(), IFiler", "class A : Lists() { override func Give(): String? = null }", "SILK2126 1:43: 'Give' returns 'String?', but 'IFiler.Give' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    [InlineData("public interface Names : IFiler { override var IFiler.Name: String? get() = \"\" set(value) { } }", "class A : CarefulFiler(), Names { override var Name: String = \"\" }", "SILK2126 1:54: 'Name' returns 'String', but 'IFiler.Name' returns 'String?'; a property with a setter has the same type")]
    [InlineData("", "class A : LoyalFiler(), IFiler { override func Give(): String? = null }", "SILK2126 1:56: 'Give' returns 'String?', but 'IFiler.Give' returns 'String'; an override returns the same type or a reference type that is a subtype of it")]
    // Only the first override is reported, and no class below it.
    [InlineData("", "class A : M(), IFiler\nopen class M : Filer() { override func File(name: String, number: Int): String = name }", "SILK2376 2:51: Parameter 'name' must accept null like that of 'IFiler.File'")]
    // An inherited method comes before a default.
    [InlineData("public interface Tags { func Tag(text: String?): String = \"\" }", "class A : Tagger(), Tags", "SILK2198 1:7: 'A' does not implement 'Tags.Tag(String?): String'")]
    [InlineData("public interface Tags { func Tag(text: String?): String = \"\" }", "class A : RetaggedTagger(), Tags", "SILK2198 1:7: 'A' does not implement 'Tags.Tag(String?): String'")]
    [InlineData("public interface MustTag : ITagger { override func Tag(text: String?): String }", "class A : Tagger(), MustTag", "SILK2198 1:7: 'A' does not implement 'MustTag.Tag(String?): String'")]
    [InlineData("public interface MustFile : IFiler { override func File(name: String?, number: Int): String }", "class A : Filer(), MustFile", "SILK2198 1:7: 'A' does not implement 'MustFile.File(String?, Int): String'")]
    [InlineData("", "class A : Stranger(), Gives\ninterface Gives : IDonor { override func Give(): String; override let Gift: String }", "SILK2198 1:7: 'A' does not implement 'Gives.Give(): String' and 'Gives.Gift: String'")]
    [InlineData("public interface Log { func Write(text: String?): String = \"\" }\npublic interface Sized { func Write(text: String): String = \"\" }", "class A : Log, Sized", "SILK2267 1:16: 'A' inherits 'Write' from both 'Log' and 'Sized'; override it to choose one")]
    public Task MemberThatDisagreesAboutNull_IsReported(string library, string program, string expected)
        => new SplitProgram(library, $"{program}\nfunc Main() {{ }}").AssertSameAsync(expected);

    /// <summary>
    /// A method that accepts null runs for every member like it, also for those that don't, and a call through several takes null.
    /// </summary>
    [Fact]
    public Task MethodThatAcceptsNull_RunsForAllMembersLikeIt() => new SplitProgram(
        """
        public open class Writer { public open func Write(text: String): String = "Writer" }
        public interface Log { func Write(text: String?): String = "Log" }
        public interface Sized { func Write(text: String): String = "Sized" }
        public interface Both : Sized, Log { override func Write(text: String?): String }
        public interface Exact { func Write(text: String): String }
        public interface Lenient { func Write(text: String?): String }
        public interface Open : Exact, Lenient
        public interface Some { func Tag(text: String): String = "Some" }
        """,
        """
        class A : Writer(), Both { override func Write(text: String?): String = "A ${text ?? "null"}" }
        struct S : Open { override func Write(text: String?): String = "S ${text ?? "null"}" }
        class T : Tagger(), ITagger { override func Tag(text: String?): String = "T ${text ?? "null"}" }
        class L : LenientTagger(), Some
        class N : Tagger(), ITagger
        func Main() {
            let a = A()
            Print("${a.Write(null)}, ${(a as Writer).Write("a")}, ${(a as Log).Write(null)}, ${(a as Sized).Write("b")}, ${(a as Both).Write(null)}")
            let inherited: Open = S()
            Print("${inherited.Write(null)}, ${(inherited as Exact).Write("c")}")
            Print("${(T() as ITagger).Tag(null)}, ${(T() as Tagger).Tag("d")}")
            Print("${(L() as Some).Tag("e")}, ${(N() as ITagger).Tag(null)}")
        }
        """).AssertSameAsync("A null, A a, A null, A b, A null\nS null, S c\nT null, T d\nlenient e, tagged null\n");

    /// <summary>
    /// No program could override the method if an interface that it cannot name were an obstacle.
    /// </summary>
    [Fact]
    public Task OverrideInAClassWhoseInterfaceNoProgramCanName_IsValid() => AssertRunsAsync(
        "class A : HiddenTagger() { override func Tag(text: String): String = \"A ${text.Length}\" }\nfunc Main() { Print(A().Tag(\"a\")) }",
        "A 1\n",
        WithLibrary);

    private const string OverridesAndImplements = """
        public open class Both : Filer(), IFiler {
            override func File(name: String, number: Int): String = "Both ${name.Length}"
            override func IFiler.File(name: String?, number: Int): String = "explicit ${name ?? "null"}"
            override var Name: String = "both"
            override var IFiler.Name: String? = null
            override func Give(): String = "given"
        }
        """;

    /// <summary>
    /// An explicit implementation takes the null, in Silk or in C#, and so does another method that the C# class has for the interface.
    /// An override further down then needs nothing.
    /// </summary>
    [Fact]
    public async Task OverrideInAClassWhoseBaseHasTheInterface_CanBeBesideAnExplicitImplementation()
    {
        const string Program = """
            class Below : Both() { override func File(name: String, number: Int): String = "Below ${name.Length}" }
            class Careful : CarefulFiler() {
                override func File(name: String, number: Int): String = "Careful ${name.Length}"
                override var Name: String = ""
                override func Give(): String? = null
            }
            class Renamed : RenamedFiler() {
                override func File(name: String, number: Int): String = "Renamed ${name.Length}"
                override func FileAny(name: String?, number: Int): String = "any ${name ?? "null"}"
            }
            func Show(filer: IFiler) {
                filer.Name = null
                Print("${filer.File(null, 1)}, ${filer.Name}, ${filer.Give()}")
            }
            func Main() {
                Show(Both())
                Show(Below())
                Show(Careful())
                Show(Renamed())
                Print("${Both().File("ab", 1)}, ${Below().File("ab", 1)}, ${Both().Name}")
            }
            """;
        const string Output = """
            explicit null, null, given
            explicit null, null, given
            Careful 4, none, none
            any null, none, none
            Both 2, Below 2, both

            """;
        await AssertRunsAsync($"{OverridesAndImplements}\n{Program}", Output, WithLibrary);
        await AssertRunsWithLibraryAsync(OverridesAndImplements, Program, Output, WithLibrary);
    }

    /// <summary>
    /// A C# method that implements the interface calls the one of its base class, whatever overrides that.
    /// </summary>
    [Fact]
    public Task OverrideThatDoesNotRunForTheInterface_MayDisagreeAboutNull() => new SplitProgram(
        "public open class M : LoyalFiler() { override func File(name: String, number: Int): String = \"M $name\" }",
        """
        class A : M() { override func Give(): String? = "own"; override var Name: String = "A" }
        func Main() {
            let a = A()
            Print("${(a as IFiler).File("a", 1)}, ${a.File("b", 1)}, ${a.Give()}, ${(a as IFiler).Name}, ${a.Name}")
        }
        """).AssertSameAsync("careful a, M b, own, careful, A\n");

    /// <summary>
    /// A method of a library that may return null stays the one for the member, which it does not fit.
    /// </summary>
    [Fact]
    public void MethodOfALibraryThatMayReturnNull_ComesBeforeADefault()
    {
        const string Main = "\nfunc Main() { }";
        using var library = new SilkLibrary("Lib", "public open class Own : CarefulFiler() { override func Give(): String? = null }\npublic interface Gives { func Give(): String = \"\" }" + Main, WithLibrary);
        AssertDiagnostics(
            library.Options,
            $"class A : Own(), IFiler\nclass B : Own(), Gives{Main}",
            "SILK2198 1:7: 'A' does not implement 'IFiler.Give(): String'",
            "SILK2198 2:7: 'B' does not implement 'Gives.Give(): String'");
    }
}
