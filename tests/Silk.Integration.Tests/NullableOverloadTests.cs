using Silk.Compiler.Diagnostics;
using Silk.Testing;
using static Silk.Integration.Tests.LibraryInterfaceTests;
using static Silk.Testing.ProgramRunner;
using static Silk.Testing.TestReferences;

namespace Silk.Integration.Tests;

/// <summary>
/// Overloads whose parameter types differ in whether they are nullable (rules 4.17.1 and 4.17.2), and methods that .NET would
/// take for one another because only that tells them apart.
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

    private const string Writers = """
        public open class Writer { public open func Write(text: String): String = "Writer ${text.Length}" }
        public interface Log { func Write(text: String?): String = "Log ${text ?? "null"}" }
        public interface Loud : Log { override func Write(text: String?): String = "LOG ${text ?? "null"}" }
        public interface Quiet : Log { override func Log.Write(text: String?): String = "log ${text ?? "null"}" }
        """;

    private const string Test = """
        func Test(writer: Writer, log: Log) { Print("${writer.Write("a")}, ${log.Write("b")}, ${log.Write(null)}") }
        """;

    /// <summary>
    /// .NET would take the method of the base class for the default of the interface, which it does not implement. The default
    /// stays, whatever an override of the method does.
    /// </summary>
    [Fact]
    public Task DefaultBesideAMethodThatTakesNoNull_Stays() => AssertRunsWithLibraryAsync(
        Writers,
        $$"""
        {{Test}}
        open class A : Writer(), Log
        class B : Writer(), Log { override func Write(text: String) = "B" }
        class C : A() { override func Write(text: String) = "C" }
        class D : A(), Log { override func Write(text: String) = "D" }
        class E : A(), Loud
        class F : Writer(), Quiet
        class G : A(), Log { override func Log.Write(text: String?) = "G ${text ?? "null"}" }
        abstract class H : Writer(), Log
        class I : H() { override func Write(text: String) = "I" }
        class J : H(), Loud { override func Write(text: String) = "J" }
        func Main() {
            Test(A(), A()); Test(B(), B()); Test(C(), C()); Test(D(), D()); Test(E(), E())
            Test(F(), F()); Test(G(), G()); Test(I(), I()); Test(J(), J())
            let a = A()
            Print("${a.Write("a")}, ${a.Write(null)}")
        }
        """,
        """
        Writer 1, Log b, Log null
        B, Log b, Log null
        C, Log b, Log null
        D, Log b, Log null
        Writer 1, LOG b, LOG null
        Writer 1, log b, log null
        Writer 1, G b, G null
        I, Log b, Log null
        J, LOG b, LOG null
        Writer 1, Log null

        """);

    [Fact]
    public Task DefaultThatALibraryClassKeeps_StaysInItsSubclasses() => AssertRunsWithLibraryAsync(
        $$"""
        {{Writers}}
        public open class A : Writer(), Log
        public abstract class B : Writer(), Log
        """,
        $$"""
        {{Test}}
        class C : A() { override func Write(text: String) = "C" }
        class D : A(), Log { override func Write(text: String) = "D" }
        class E : A(), Loud
        class F : B()
        class G : B(), Log { override func Write(text: String) = "G" }
        func Main() { Test(C(), C()); Test(D(), D()); Test(E(), E()); Test(F(), F()); Test(G(), G()) }
        """,
        """
        C, Log b, Log null
        D, Log b, Log null
        Writer 1, LOG b, LOG null
        Writer 1, Log b, Log null
        G, Log b, Log null

        """);

    /// <summary>The other way round, the method would also run for the interface.</summary>
    [Fact]
    public Task DefaultBesideAMethodThatTakesNull_Stays() => AssertRunsWithLibraryAsync(
        """
        public open class Writer { public open func Write(text: String?): String = "Writer ${text ?? "null"}" }
        public interface Log { func Write(text: String): String = "Log ${text.Length}" }
        """,
        """
        class A : Writer(), Log
        func Main() { let a = A(); Print("${a.Write("a")}, ${a.Write(null)}, ${(a as Log).Write("b")}") }
        """,
        "Writer a, Writer null, Log 1\n");

    /// <summary>
    /// A method that takes no null never implements one that takes it, whichever assembly either is in, and an explicit
    /// implementation runs beside it.
    /// </summary>
    [Fact]
    public async Task AbstractMemberBesideAMethodThatDiffersInNull_NeedsAnExplicitImplementation()
    {
        const string Library = """
            public open class Writer { public open func Write(text: String): String = "Writer ${text.Length}" }
            public interface Log { func Write(text: String?): String }
            public abstract class Logged : Writer(), Log
            """;
        const string Main = "\nfunc Main() { }";
        const string Leaves = "class A : Writer(), Log\nclass B : Logged()";
        AssertDiagnostics(
            $"{Leaves}\n{Library}{Main}",
            "SILK2198 1:7: 'A' does not implement 'Log.Write(String?): String'",
            "SILK2198 2:7: 'B' does not implement 'Log.Write(String?): String'");
        using (var library = new SilkLibrary("Lib", Library + Main))
        {
            AssertDiagnostics(
                library.Options,
                Leaves + Main,
                "SILK2198 1:7: 'A' does not implement 'Log.Write(String?): String'",
                "SILK2198 2:7: 'B' does not implement 'Log.Write(String?): String'");
        }

        await AssertRunsWithLibraryAsync(
            Library,
            $$"""
            {{Test}}
            class A : Writer(), Log { override func Log.Write(text: String?) = "A ${text ?? "null"}" }
            class B : Logged(), Log { override func Log.Write(text: String?) = "B ${text ?? "null"}"; override func Write(text: String) = "own" }
            func Main() { Test(A(), A()); Test(B(), B()) }
            """,
            "Writer 1, A b, A null\nown, B b, B null\n");
    }

    /// <summary>
    /// What is nullable chooses between two inherited methods that .NET cannot tell apart, also if they are those of a library.
    /// </summary>
    [Fact]
    public async Task InheritedMethodsThatDifferInNull_AreChosenByTheArgument()
    {
        const string Library = """
            public interface Log { func Write(text: String?): String = "Log ${text ?? "null"}" }
            public interface Sized { func Write(text: String): String = "Sized ${text.Length}" }
            public interface Both : Log, Sized
            """;
        const string Program = """
            class A : Log, Sized
            struct S : Both { override func Log.Write(text: String?) = "S ${text ?? "null"}" }
            func Main() {
                let some: String? = "ab"
                Print("${A().Write("ab")}, ${A().Write(some)}, ${A().Write(null)}")
                let both: Both = S()
                Print("${both.Write("ab")}, ${both.Write(some)}, ${both.Write(null)}")
            }
            """;
        const string Output = "Sized 2, Log ab, Log null\nSized 2, S ab, S null\n";
        await AssertRunsAsync($"{Library}\n{Program}", Output);
        await AssertRunsWithLibraryAsync(Library, Program, Output);
    }

    /// <summary>
    /// Only between two methods of C# does it not choose, because neither says more than the other there.
    /// </summary>
    [Fact]
    public async Task InheritedMethodsThatDifferInNull_AreChosenWhereOneIsOfSilk()
    {
        const string Library = """
            public interface Named { func Label(text: String): String }
            public interface Both : ILabeler, Named
            public interface Own : ILabeler, Named { override func Label(text: String): String = "Own ${text.Length}" }
            """;
        const string Program = """
            class A : Both { override func Named.Label(text: String) = "A ${text.Length}" }
            class B : Own
            func Show(both: Both) { Print("${both.Label("ab")}, ${both.Label(null)}") }
            func Main() { Show(A()); Print("${B().Label("ab")}, ${B().Label(null)}") }
            """;
        const string Output = "A 2, labeled null\nOwn 2, labeled null\n";
        await AssertRunsAsync($"{Library}\n{Program}", Output, WithLibrary);
        await AssertRunsWithLibraryAsync(Library, Program, Output, WithLibrary);
    }

    /// <summary>
    /// The note names the member that the inherited method does not implement.
    /// </summary>
    [Fact]
    public void MethodBesideOneOfDotNet_IsAdvisedForTheMemberThatNeedsIt()
    {
        var (diagnostics, _) = CompileWithErrors(
            "interface Tags { func Tag(text: String?): String }\nclass A : Tagger(), ITagger, Tags { override func Tag(text: String?): String = text ?? \"\" }\nfunc Main() { }",
            WithLibrary);
        Assert.Equal(
            "To have both, implement 'Tags.Tag(text: String?)' explicitly, as 'override func Tags.Tag'",
            Assert.Single(diagnostics).Notes[^1].Message);
    }

    /// <summary>
    /// What the closest method that .NET runs says about null counts, also if one that it overrides or hides says something else.
    /// </summary>
    [Fact]
    public async Task ClosestMethodOfSeveralThatDifferInNull_Counts()
    {
        const string Library = """
            public interface Any { func Tag(text: String?): String = "any" }
            public interface Some { func Tag(text: String): String = "some" }
            public open class Own : SevereTagger() { override func Tag(text: String): String = "own ${text.Length}" }
            """;
        const string Program = """
            class A : LenientTagger(), Any
            class B : LenientTagger(), Some
            class C : SevereTagger(), Any
            class D : SevereTagger(), Some
            class E : RetaggedTagger(), Any
            class F : RetaggedTagger(), Some
            class G : Own(), Any
            class H : SevereTagger(), Any { override func Tag(text: String): String = "H ${text.Length}" }
            func Show(all: Any) { Print("${all.Tag(null)}, ${(all as Tagger).Tag("a")}") }
            func ShowSome(some: Some) { Print("${some.Tag("a")}, ${(some as Tagger).Tag("a")}") }
            func Main() {
                Show(A())
                ShowSome(B())
                Show(C())
                ShowSome(D())
                Show(E())
                ShowSome(F())
                Show(G())
                Show(H())
            }
            """;
        const string Output = """
            lenient null, lenient a
            some, lenient a
            any, severe a
            severe a, severe a
            any, lenient a
            new a, lenient a
            any, own 1
            any, H 1

            """;
        await AssertRunsAsync($"{Library}\n{Program}", Output, WithLibrary);
        await AssertRunsWithLibraryAsync(Library, Program, Output, WithLibrary);
    }

    /// <summary>
    /// Without a default, a member that the closest method does not implement is missing.
    /// </summary>
    [Theory]
    [InlineData("class A : SevereTagger(), Tags")]
    [InlineData("class A : RetaggedTagger(), Tags")]
    [InlineData("class A : SevereTagger(), Tags { override func Tag(text: String): String = text }")]
    public void MethodThatACloserOneReplaces_ImplementsNothing(string program)
    {
        const string Library = "public interface Tags { func Tag(text: String?): String }";
        const string Main = "\nfunc Main() { }";
        const string Expected = "SILK2198 1:7: 'A' does not implement 'Tags.Tag(String?): String'";
        AssertDiagnostics(WithLibrary, $"{program}\n{Library}{Main}", Expected);
        using var library = new SilkLibrary("Lib", Library + Main, WithLibrary);
        AssertDiagnostics(library.Options, program + Main, Expected);
    }

    /// <summary>
    /// An override has the nulls of the closest method, also if that overrides a C# one that overrides another with the same nulls.
    /// </summary>
    [Theory]
    [InlineData("SevereTagger", "String", "String?")]
    [InlineData("LenientTagger", "String?", "String")]
    public void Override_KeepsTheNullsOfTheClosestMethod(string baseClass, string closest, string own)
    {
        const string Main = "\nfunc Main() { }";
        var declared = $"public open class Own : {baseClass}() {{ override func Tag(text: {closest}): String = \"\" }}";
        var program = $"class A : Own() {{ override func Tag(text: {own}): String = \"\" }}";
        var expected = $"SILK2125 1:33: 'Tag({own})' overrides nothing; 'Own' declares 'Tag({closest})'";
        AssertDiagnostics(WithLibrary, $"{program}\n{declared}{Main}", expected);
        using var library = new SilkLibrary("Lib", declared + Main, WithLibrary);
        AssertDiagnostics(library.Options, program + Main, expected);
    }

    /// <summary>
    /// The error is the same beside a method of a library, where a note shows the signature of that.
    /// </summary>
    [Fact]
    public void MethodThatDiffersFromOneOfALibraryInNull_IsAnError()
    {
        using var library = new SilkLibrary("Lib", $"{Writers}\nfunc Main() {{ }}");
        var (diagnostics, _) = CompileWithErrors(
            """
            class A : Writer() { func Write(text: String?) = "A" }
            class B : Log { func Write(text: String) = "B" }
            func Main() { }
            """, library.Options);
        const string Error = "is already declared; overloads cannot differ only in whether a reference type is nullable";
        Assert.Equal([$"Function 'Writer.Write' {Error}", $"Function 'Log.Write' {Error}"], diagnostics.Select(static diagnostic => diagnostic.Message));
        Assert.Equal(
            [
                "The inherited one is 'Writer.Write(text: String)'",
                "The inherited one is 'Log.Write(text: String?)'",
                "To have both, implement 'Log.Write(text: String?)' explicitly, as 'override func Log.Write'",
            ],
            diagnostics.SelectMany(static diagnostic => diagnostic.Notes).Select(static note => note.Message));
    }

    /// <summary>
    /// A C# class implements a method of a C# interface although only that takes null, as in C#, which warns. With Silk on one
    /// side it does not (rules 4.9.1 and 4.10.3).
    /// </summary>
    [Fact]
    public async Task DotNetMethodThatTakesNoNull_ImplementsOnlyOneOfDotNet()
    {
        await AssertRunsAsync("""
            class A : Tagger(), ITagger, IJoiner
            interface Tags { func Tag(text: String?): String = "Tags ${text ?? "null"}" }
            class B : Tagger(), Tags
            open class Own { open func Label(text: String): String = "Own ${text.Length}" }
            class C : Own(), ILabeler
            class D : Own(), ILoudLabeler { override func ILabeler.Label(text: String?): String = "D ${text ?? "null"}" }
            func Main() {
                let a = A()
                Print("${(a as ITagger).Tag(null)}, ${(a as IJoiner).Join("a b".Split(' '))}")
                Print("${B().Tag("a")}, ${(B() as Tags).Tag(null)}")
                Print("${C().Label("a")}, ${(C() as ILabeler).Label(null)}, ${(D() as ILabeler).Label(null)}")
            }
            """, """
            tagged null, joined 2
            tagged a, Tags null
            Own 1, labeled null, D null

            """, WithLibrary);
        AssertDiagnostics(
            WithLibrary,
            """
            open class Own { open func Tag(text: String): String = text; open func Label(text: String): String = text }
            class A : Own(), ITagger
            interface Tags { func Tag(text: String?): String }
            class B : Tagger(), Tags
            class C : Own(), ILoudLabeler
            func Main() { }
            """,
            "SILK2198 2:7: 'A' does not implement 'ITagger.Tag(String?): String'",
            "SILK2198 4:7: 'B' does not implement 'Tags.Tag(String?): String'",
            "SILK2226 5:18: 'C' cannot implement 'ILabeler.Label' because .NET would then run 'Own.Label' for 'ILabeler.Label', which differs in what is nullable; implement it explicitly, as 'override func ILabeler.Label'");
    }

    private const string TaggerOverride = "public open class Own : Tagger() { override func Tag(text: String): String = \"own ${text.Length}\" }";

    private const string SettledTagger = "public open class Settled : Tagger(), ITagger";

    /// <summary>
    /// Once a class of Silk overrides a C# method that takes no null, that does not implement the one of a C# interface that
    /// does (rule 4.10.3). The class that lists the interface can be the one with the override, or one below or above it.
    /// </summary>
    [Theory]
    [InlineData("", "class A : Tagger(), ITagger { override func Tag(text: String): String = text }", "'A.Tag(text: String)' takes no null; implement")]
    [InlineData("", "class A : StrictTagger(), ITagger { override func Tag(text: String): String = text }", "'A.Tag(text: String)' takes no null; implement")]
    [InlineData(TaggerOverride, "class A : Own(), ITagger", "'Own.Tag(text: String)' takes no null; implement")]
    [InlineData(SettledTagger, "class A : Settled() { override func Tag(text: String): String = text }", "'A.Tag(text: String)' takes no null; list 'ITagger' and implement")]
    [InlineData("public abstract class Settled : Tagger(), ITagger", "class A : Settled() { override func Tag(text: String): String = text }", "'A.Tag(text: String)' takes no null; list 'ITagger' and implement")]
    public void OverrideOfADotNetMethodThatTakesNoNull_ImplementsNoneThatDoes(string declarations, string program, string note)
    {
        const string Main = "\nfunc Main() { }";
        AssertError(CompileWithErrors($"{program}\n{declarations}{Main}", WithLibrary).Diagnostics);
        using var library = new SilkLibrary("Lib", declarations + Main, WithLibrary);
        AssertError(CompileWithErrors(program + Main, library.Options).Diagnostics);

        void AssertError(IEnumerable<Diagnostic> diagnostics)
        {
            var diagnostic = Assert.Single(diagnostics);
            Assert.Equal("'A' does not implement 'ITagger.Tag(String?): String'", diagnostic.Message);
            Assert.Equal($"{note} the member explicitly, as 'override func ITagger.Tag(text: String?)'", Assert.Single(diagnostic.Notes).Message);
        }
    }

    /// <summary>
    /// What the note of that error says compiles, and the null reaches only the explicit implementation. A default of the
    /// interface needs none, because it stays where the class lists the interface.
    /// </summary>
    [Fact]
    public async Task OverrideOfADotNetMethodThatTakesNoNull_CanBeBesideAnExplicitImplementation()
    {
        const string Library = $$"""
            {{TaggerOverride}}
            {{SettledTagger}}
            public open class OwnLabel : LabelMaker() { override func Label(text: String): String = "own ${text.Length}" }
            """;
        const string Program = """
            class A : Tagger(), ITagger {
                override func Tag(text: String): String = "A ${text.Length}"
                override func ITagger.Tag(text: String?): String = "explicit ${text ?? "null"}"
            }
            class B : Own(), ITagger { override func ITagger.Tag(text: String?): String = "below ${text ?? "null"}" }
            class C : Settled(), ITagger {
                override func Tag(text: String): String = "C ${text.Length}"
                override func ITagger.Tag(text: String?): String = "again ${text ?? "null"}"
            }
            class D : LooseText(), ITexter { override func Text(text: String?): String = "D ${text ?? "null"}" }
            class E : OwnLabel(), ILabeler
            func Show(all: ITagger, some: Tagger) { Print("${all.Tag(null)}, ${some.Tag("a")}") }
            func Main() {
                Show(A(), A())
                Show(B(), B())
                Show(C(), C())
                Show(Settled(), Settled())
                Print("${(D() as ITexter).Text(null)}, ${(E() as ILabeler).Label(null)}, ${E().Label("a")}")
            }
            """;
        const string Output = """
            explicit null, A 1
            below null, own 1
            again null, C 1
            tagged null, tagged a
            D null, labeled null, own 1

            """;
        await AssertRunsAsync($"{Library}\n{Program}", Output, WithLibrary);
        await AssertRunsWithLibraryAsync(Library, Program, Output, WithLibrary);
    }

    /// <summary>
    /// The override itself keeps the null of the C# method (rule 4.9.1), and a property with a setter has the type of both.
    /// </summary>
    [Fact]
    public void OverrideOfADotNetMember_KeepsWhatItTakes() => AssertDiagnostics(
        WithLibrary,
        """
        class A : Tagger(), ITagger { override func Tag(text: String?): String = "" }
        class B : StrictTagger(), ITagger { override func Tag(text: String?): String = "" }
        class C : FullSlot(), IGappedTextSlot { override var Slot: String = "" }
        open class Own : FullSlot() { override var Slot: String = "" }
        class D : Own(), IGappedTextSlot
        func Main() { }
        """,
        "SILK2125 1:45: 'Tag(String?)' overrides nothing; 'Tagger' declares 'Tag(String)'",
        "SILK2125 2:51: 'Tag(String?)' overrides nothing; 'StrictTagger' declares 'Tag(String)'",
        "SILK2210 3:60: Property 'Slot' must have type 'String?' like 'IGappedTextSlot.Slot', because it has a setter",
        "SILK2198 5:7: 'D' does not implement 'IGappedTextSlot.Slot: String?'");
}
