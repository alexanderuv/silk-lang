using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Silk.Compiler.Diagnostics;
using static Silk.Integration.Tests.ProgramRunner;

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
