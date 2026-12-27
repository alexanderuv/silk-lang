using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Compiler.Diagnostics;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class OverloadTests
{
    private const string Program = """
        func Describe(value: Int): String = "one: $value"
        func Describe(value: Int, unit: String): String = "two: $value $unit"
        func Describe(count: Long): String = "count: $count"

        func Main() {
            Print(Describe(value: 1))
            Print(Describe(2, "kg"))
            Print(Describe(count: 3))
            Print(Describe(value: 4, unit: "g"))
        }
        """;

    [Fact]
    public async Task Calls_SelectOverloadsByArityAndArgumentNames()
    {
        await AssertRunsAsync(Program, """
            one: 1
            two: 2 kg
            count: 3
            two: 4 g

            """);
    }

    [Fact]
    public async Task Calls_SelectOverloadsByArgumentType()
    {
        await AssertRunsAsync("""
            func Describe(value: Int): String = "Int $value"
            func Describe(value: Double): String = "Double $value"
            func Measure(value: Long): String = "Long $value"
            func Measure(value: String): String = "String $value"

            func Main() {
                Print(Describe(2))
                Print(Describe(2.5))
                let n: Int = 3
                Print(Measure(n))
                Print(Measure("four"))
            }
            """, """
            Int 2
            Double 2.5
            Long 3
            String four

            """);
    }

    [Fact]
    public async Task ConditionalArgument_SelectsTheOverloadItsLiteralsAdaptTo()
    {
        await AssertRunsAsync("""
            func Describe(value: UInt8): String = "UInt8 $value"
            func Describe(value: String): String = "String $value"

            func Main() {
                let c = false
                Print(Describe(if c { 1 } else { 250 }))
            }
            """, """
            UInt8 250

            """);
    }

    [Fact]
    public async Task WhenAndTernaryArguments_SelectTheOverloadTheirLiteralsAdaptTo()
    {
        await AssertRunsAsync("""
            func Describe(value: UInt8): String = "UInt8 $value"
            func Describe(value: String): String = "String $value"

            func Main() {
                let c = true
                Print(Describe(when { c -> 200; else -> 0 }))
                Print(Describe(c ? 7 : 8))
            }
            """, """
            UInt8 200
            UInt8 7

            """);
    }

    [Fact]
    public async Task ConditionalArgumentWithoutATypeOfItsOwn_SelectsTheOnlyOverloadItsBranchesConvertTo()
    {
        // Int16 and UInt16 have no common type, but both convert to Double.
        await AssertRunsAsync("""
            func Show(value: Double) { Print("D $value") }
            func Show(value: String) { Print("S $value") }

            func Main() {
                let c = false
                let a: Int16 = 1
                let b: UInt16 = 2
                Show(if c { a } else { b })
                Show(when { c -> a; else -> b })
                Show(c ? a : b)
            }
            """, """
            D 2
            D 2
            D 2

            """);
    }

    [Fact]
    public async Task ConditionalArgumentWithoutATypeOfItsOwn_SelectsTheOverloadWhoseParameterTypeConvertsToTheOther()
    {
        // Both branches convert to Float and to Double; Float converts to Double, so it wins.
        await AssertRunsAsync("""
            func Show(value: Double) { Print("D $value") }
            func Show(value: Float) { Print("F $value") }

            func Main() {
                let c = true
                let a: Int16 = 1
                let b: UInt16 = 2
                Show(if c { a } else { b })
            }
            """, """
            F 1

            """);
    }

    [Fact]
    public async Task OverloadsChosenByType_CallTheirOwnDefaultStub()
    {
        await AssertRunsAsync("""
            func Measure(value: Int, unit: String = "kg", digits: UInt8 = 1): String = "$value $unit/$digits"
            func Measure(value: Double, unit: String = "l", digits: UInt8 = 2): String = "$value $unit/$digits"

            func Main() {
                Print(Measure(2))
                Print(Measure(2.5))
                Print(Measure(3, "g"))
                Print(Measure(3.5, "ml"))
                Print(Measure(4, "t", 7))
                let f: Float = 1.5f
                Print(Measure(f))
            }
            """, """
            2 kg/1
            2.5 l/2
            3 g/1
            3.5 ml/2
            4 t/7
            1.5 l/2

            """);
    }

    [Fact]
    public async Task OverloadChosenByType_ThroughReorderedNamedArguments_EvaluatesThemInSourceOrder()
    {
        await AssertRunsAsync("""
            func Tag(text: String): String {
                Print("eval $text")
                return text
            }

            func Number(value: Int): Int {
                Print("eval $value")
                return value
            }

            func Show(a: String, b: Int): String = "SI $a $b"
            func Show(a: Int, b: String): String = "IS $a $b"

            func Main() {
                Print(Show(b: Tag("x"), a: Number(1)))
                Print(Show(b: Number(2), a: Tag("y")))
            }
            """, """
            eval x
            eval 1
            IS 1 x
            eval 2
            eval y
            SI y 2

            """);
    }

    [Fact]
    public async Task OverloadChosenByType_SkippingADefaultedParameter_UsesItsOwnDefault()
    {
        await AssertRunsAsync("""
            func Format(value: Int, prefix: String = "<", pad: Int = 0): String = "$prefix$value/$pad"
            func Format(value: Double, prefix: String = "[", pad: Int = 1): String = "$prefix$value/$pad"

            func Main() {
                Print(Format(2, pad: 3))
                Print(Format(2.5, pad: 4))
                Print(Format(pad: 5, value: 6))
            }
            """, """
            <2/3
            [2.5/4
            <6/5

            """);
    }

    [Fact]
    public void AmbiguousCall_ListsTheEquallySpecificCandidates()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func Add(a: Int, b: Long): Long = a + b
            func Add(a: Long, b: Int): Long = a + b
            func Main() {
                let n: Int = 1
                Print(Add(n, n))
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.AmbiguousCall, diagnostic.Descriptor);
        Assert.Equal("""
            prog.silk:5:11: error: The call to 'Add' is ambiguous between 2 overloads
            prog.silk:1:6: note: Candidate: Add(a: Int, b: Long)
            prog.silk:2:6: note: Candidate: Add(a: Long, b: Int)
            """, DiagnosticFormatter.Format(diagnostic, source, "prog.silk"));
    }

    /// <summary>
    /// <c>F</c>, <c>Box</c> and <c>Put</c> have an overload that is more specific than a second, which is more specific than a
    /// third, but it is not more specific than the third itself. Each <c>G</c> is less specific than another.
    /// </summary>
    private const string WithoutAClosest = """
        interface Pet
        interface Named
        interface BigPet : Pet
        open class Animal
        open class Dog : Animal(), Pet
        class Puppy : Dog(), BigPet, Named
        func F(x: Animal, y: BigPet): String = "1"
        func F(x: BigPet, y: Pet): String = "2"
        func F(x: Pet, y: Named): String = "3"
        func G(x: Animal, y: BigPet, z: Pet): String = "1"
        func G(x: BigPet, y: Pet, z: Named): String = "2"
        func G(x: Pet, y: Named, z: BigPet): String = "3"
        func H(x: Dog?, y: BigPet, z: Named): String = "1"
        func H(x: BigPet, y: Pet, z: Dog): String = "2"
        func H(x: Animal, y: Animal, z: Animal): String = "3"
        open class Box {
            let Text: String
            init(x: Animal, y: BigPet) { Text = "1" }
            init(x: BigPet, y: Pet) { Text = "2" }
            init(x: Pet, y: Named) { Text = "3" }
            func Put(x: Animal, y: BigPet): String = "1"
            func Put(x: BigPet, y: Pet): String = "2"
            func Put(x: Pet, y: Named): String = "3"

        """;

    [Fact]
    public void CallWithoutAnOverloadMoreSpecificThanEveryOther_IsReported() => AssertDiagnostics(
        $$"""
        {{WithoutAClosest}}
            func Fill(p: Puppy): String = Put(p, p)
        }
        class PuppyBox : Box { init(p: Puppy) : super(p, p) { } }
        func Main() {
            let p = Puppy()
            Print(F(p, p))
            Print(G(p, p, p))
            Print(Box(p, p as Pet).Put(p, p))
        }
        """,
        "SILK2056 25:35: The call to 'Box.Put' is ambiguous between 2 overloads",
        "SILK2056 27:41: The call to 'Box' is ambiguous between 2 overloads",
        "SILK2056 30:11: The call to 'F' is ambiguous between 2 overloads",
        "SILK2056 31:11: The call to 'G' is ambiguous between 3 overloads",
        "SILK2056 32:28: The call to 'Box.Put' is ambiguous between 2 overloads");

    /// <summary>
    /// Other arguments leave out one of the overloads, or make one more specific than both others. The first <c>H</c> is more
    /// specific than the third only because <c>Dog?</c> is closer than <c>Animal</c> (rule 4.17.2).
    /// </summary>
    [Fact]
    public Task CallWithAnOverloadMoreSpecificThanEveryOther_Runs() => AssertRunsAsync($$"""
        {{WithoutAClosest}}
        }
        func Main() {
            let p = Puppy()
            let pet: Pet = p
            let animal: Animal = p
            Print("${F(p, pet)} ${F(animal, p)} ${F(pet, p)} ${G(p, p, pet)} ${H(p, p, p)}")
            Print("${Box(p, pet).Text} ${Box(p, pet).Put(pet, p)}")
        }
        """, "2 1 3 1 1\n2 3\n");

    [Fact]
    public async Task Overloads_AreEmittedAsMethodsWithTheSameName()
    {
        await RunAsync(Program, inspectAssembly: assembly =>
        {
            using var pe = new PEReader(new MemoryStream(assembly));
            var reader = pe.GetMetadataReader();

            var describes = reader.MethodDefinitions
                .Select(reader.GetMethodDefinition)
                .Where(method => reader.GetString(method.Name) == "Describe")
                .Select(method => method.GetParameters().Select(p => reader.GetString(reader.GetParameter(p).Name)))
                .ToList();

            Assert.Equal([["value"], ["value", "unit"], ["count"]], describes);
        });
    }

    [Fact]
    public async Task OverloadsWithDefaults_EachCallTheirOwnDefaultStub()
    {
        await AssertRunsAsync("""
            func Measure(value: Int, unit: String = "kg"): String = "$value $unit"
            func Measure(count: Long, unit: String = "pieces"): String = "$count $unit"

            func Main() {
                Print(Measure(value: 1))
                Print(Measure(count: 2))
                Print(Measure(value: 3, unit: "g"))
            }
            """, """
            1 kg
            2 pieces
            3 g

            """);
    }

    [Fact]
    public async Task V3DoneWhenProgram_PrintsExpectedOutput()
    {
        // The program from #4, exactly as written there.
        await AssertRunsAsync("""
            func Greet(name: String, greeting: String = "Hello"): String = "$greeting, $name!"

            func Describe(value: Int): String = "Int $value"
            func Describe(value: Double): String = "Double $value"

            func Factorial(n: Int): Int = n <= 1 ? 1 : n * Factorial(n - 1)

            func Main() {
                Print(Greet("Alice"))
                Print(Greet("Bob", greeting: "Hi"))
                Print(Describe(2))
                Print(Describe(2.5))
                Print(Factorial(5))
            }
            """, "Hello, Alice!\nHi, Bob!\nInt 2\nDouble 2.5\n120\n");
    }

    [Fact]
    public async Task CallTiedWithAnOverloadThatFillsADefault_RunsTheOverloadWithoutDefaults()
    {
        await AssertRunsAsync("""
            func Pad(width: Int = 1): String = "one $width"
            func Pad(width: Int, fill: Int = 0): String = "two $width $fill"

            func Main() {
                Print(Pad())
                Print(Pad(2))
                Print(Pad(3, 4))
                Print(Pad(width: 5, fill: 6))
                Print(Pad(fill: 7, width: 8))
            }
            """, """
            one 1
            one 2
            two 3 4
            two 5 6
            two 8 7

            """);
    }

    [Fact]
    public async Task SpecExampleOfTheDefaultsTieBreak_Runs()
    {
        await AssertRunsAsync("""
            func Pad(width: Int): String = "$width"
            func Pad(width: Int, fill: Int = 0): String = "$width $fill"
            func Pad(width: Int, label: String = ""): String = "$width $label"

            func Main() {
                Print(Pad(3))
                Print(Pad(3, 4))
            }
            """, """
            3
            3 4

            """);
    }

    [Fact]
    public void CallTiedOnAnErroneousParameterType_ReportsOnlyThatError()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func Pick(value: Foo): Int = 1
            func Pick(value: Bar, n: Int = 0): String = "x"
            func Main() {
                let s: String = Pick(1)
                Print(s)
            }
            """);

        Assert.Equal(
            [
                "prog.silk:1:18: error: The type 'Foo' could not be found",
                "prog.silk:2:18: error: The type 'Bar' could not be found",
            ],
            diagnostics.Select(d => DiagnosticFormatter.Format(d, source, "prog.silk")));
    }

    [Fact]
    public void OverloadsWithDefaults_HaveDistinctStubs_EachCallingItsOwnOverload()
    {
        WithLoadedProgram("""
            public func Measure(value: Int, unit: String = "kg"): String = "Int $value $unit"
            public func Measure(value: Double, unit: String = "l"): String = "Double $value $unit"
            public func Measure(value: Int, unit: String, digits: Int = 2): String = "Digits $value $unit $digits"

            func Main() { }
            """, program =>
        {
            var stubs = program.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(static method => method.Name == "Measure$default")
                .ToDictionary(static method => string.Join(", ", method.GetParameters().Select(static p => p.ParameterType.Name)));

            Assert.Equal(
                ["Int32, String, Int32", "Double, String, Int32", "Int32, String, Int32, Int32"],
                stubs.Keys);
            Assert.Equal("Int 1 kg", stubs["Int32, String, Int32"].Invoke(null, [1, null, 0b10]));
            Assert.Equal("Double 2.5 l", stubs["Double, String, Int32"].Invoke(null, [2.5, null, 0b10]));
            Assert.Equal("Digits 3 g 2", stubs["Int32, String, Int32, Int32"].Invoke(null, [3, "g", 0, 0b100]));
        });
    }

    [Fact]
    public void CallTiedBetweenOverloadsThatBothFillADefault_ProducesNoAssembly()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func Pad(width: Int, fill: Int = 0): String = "fill"
            func Pad(width: Int, label: String = ""): String = "label"
            func Main() {
                Print(Pad(1))
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.AmbiguousCall, diagnostic.Descriptor);
        Assert.Equal("""
            prog.silk:4:11: error: The call to 'Pad' is ambiguous between 2 overloads
            prog.silk:1:6: note: Candidate: Pad(width: Int, fill: Int)
            prog.silk:2:6: note: Candidate: Pad(width: Int, label: String)
            """, DiagnosticFormatter.Format(diagnostic, source, "prog.silk"));
    }

    [Fact]
    public async Task OverloadedMain_RunsTheParameterlessOverload()
    {
        await AssertRunsAsync("""
            func Main() {
                Print(Main(code: 7))
            }

            func Main(code: Int): String = "code $code"
            """, """
            code 7

            """);
    }

    [Fact]
    public void NoMatchingOverload_ProducesNoAssembly()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func Describe(value: Int): String = "one"
            func Describe(value: Int, unit: String): String = "two"
            func Main() {
                Print(Describe())
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.NoMatchingOverload, diagnostic.Descriptor);
        Assert.Equal("""
            prog.silk:4:11: error: No overload of 'Describe' accepts these arguments
            prog.silk:1:6: note: Candidate: Describe(value: Int)
            prog.silk:2:6: note: Candidate: Describe(value: Int, unit: String)
            """, DiagnosticFormatter.Format(diagnostic, source, "prog.silk"));
    }

    [Fact]
    public void DuplicateOverload_ProducesNoAssembly()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func Describe(value: Int): String = "one"
            func Describe(other: Int): Int = 1
            func Main() { }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.DuplicateOverload, diagnostic.Descriptor);
        Assert.Equal((2, 6), source.GetLineAndColumn(diagnostic.Span.Start));
    }
}
