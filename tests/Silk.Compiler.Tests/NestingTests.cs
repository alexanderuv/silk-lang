using Silk.Compiler.Tests.Binding;
using Silk.Compiler.Tests.Helpers;
using Silk.Compiler.Text;
using static Silk.Compiler.Tests.Helpers.NestedProgram;

namespace Silk.Compiler.Tests;

/// <summary>
/// Programs that nest almost too deeply. No phase overflows the stack, which would end the test process.
/// The errors of those that nest too deeply are in <see cref="NestingErrorTests"/>.
/// </summary>
[Collection(DeepStackCollection.Name)]
public sealed class NestingTests
{
    [Theory]
    [MemberData(nameof(NestedProgram.Names), MemberType = typeof(NestedProgram))]
    public void Compile_AlmostTooDeep_PassesEveryPhaseThatItReaches(string name)
    {
        var shape = All[name];
        var output = new InMemoryAssemblyOutput();

        var diagnostics = Compile(shape.AlmostTooDeep, output);

        Assert.Equal(shape.Errors, IdsOf(diagnostics));
        Assert.Equal(shape.Errors.Length == 0, output.IsWritten);
    }

    [Fact]
    public void Compile_ManyConstructsSideBySide_AreNotDeep()
    {
        // Neither what was parsed nor what an error abandoned leaves anything behind.
        var source = $"func Main() {{\n    var a = 1\n    let b = true\n{string.Concat(Enumerable.Repeat("    if b { a = (a + 1) } else { a = -a }\n    (a as)\n", Nesting.MaxDepth / 4))}}}";

        Assert.DoesNotContain(TooDeep, IdsOf(Compile(source)));
    }

    /// <summary>
    /// The looks for type arguments after each <c>a</c> go through all the arguments, which do not nest.
    /// </summary>
    [Fact]
    public void Compile_ManyComparisonsLikeTypeArgumentsSideBySide_AreNotDeep()
    {
        var arguments = string.Join(", ", Enumerable.Repeat("a<a", TooMany));

        Assert.Equal(["SILK2002"], IdsOf(Compile($"func Main() {{\n    let a = 1\n    F({arguments})\n}}\n")));
    }

    /// <summary>
    /// The look for the <c>-></c> after each outer type's parameters goes through all the types in them.
    /// </summary>
    [Fact]
    public void Parse_FunctionTypesInEachOther_WithParametersOnTheLineAfterTheReceiver_TakeLinearTime()
    {
        const int Depth = 30_000;
        var types = string.Concat(Enumerable.Repeat("A.\n(B, B, B, B, B, B, B, B, ", Depth));
        var returns = string.Concat(Enumerable.Repeat(") -> B", Depth));
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"let f: {types}B{returns}")));
        var time = System.Diagnostics.Stopwatch.StartNew();

        Nesting.RunWithEnoughStack(parser.Parse);

        Assert.Empty(parser.Diagnostics);
        Assert.InRange(time.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(20));
    }

    /// <summary>
    /// The look for the <c>-></c> of an entry goes past the brackets on its way, and happens once for a line that the parser asks about many
    /// times. Each source has a <c>|</c> where a line starts with a <c>.</c>, and takes about as long with something else there, which
    /// needs no look.
    /// </summary>
    [Theory]
    [InlineData("in the conditions of each other")]
    [InlineData("after nested operators")]
    [InlineData("in comparisons like type arguments")]
    [InlineData("in a 'when' on the line of another")]
    public void LooksForTheArrowOfAnEntry_TakeLinearTime(string arrangement)
    {
        const int Count = 4_000;
        var (entries, other) = arrangement switch
        {
            "in the conditions of each other" => ($"{Repeat("1 -> 2|A(when d {\n", Count)}else -> 3{Repeat("\n}) -> 4", Count)}", "\nT."),
            "after nested operators" => ($"1 -> {Repeat("a ?? ", Count)}a|B{Repeat(", .B", Count)} -> 2", "\nT."),
            "in comparisons like type arguments" => ($"1 -> x{Repeat("<B|C> y", Count)}", " ."),
            _ => ($"1 -> x{Repeat("<B\n.C> F({ when e { 1 -> y|D -> 2 } })", Count)}", "\nT."),
        };

        AssertTakesAboutAsLong(() => TimeWith("\n."), () => TimeWith(other));

        double TimeWith(string start)
        {
            var source = $"let x = when d {{\n{entries.Replace("|", start, StringComparison.Ordinal)}\n}}";
            var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
            var time = System.Diagnostics.Stopwatch.StartNew();
            parser.Parse();
            Assert.Empty(parser.Diagnostics);
            return time.Elapsed.TotalSeconds;
        }
    }

    /// <summary>
    /// Jumps through <c>finally</c> blocks take about as long to follow as those of the same program with a <c>catch</c> instead, which no
    /// jump goes through. Work for each pair of a jump and a <c>try</c>, or of a jump and a statement of the block, takes about
    /// ten times as long here, or more.
    /// </summary>
    [Theory]
    [InlineData("in a row")]
    [InlineData("in each other")]
    [InlineData("in one block")]
    public void JumpsThroughFinally_TakeLinearTime(string arrangement)
    {
        var statements = arrangement switch
        {
            "in a row" => Repeat("try { if n == 5 { continue }; if n == 6 { break } } {last} { }\n", 5_000),
            "in each other" => Repeat("while n < 9 {\ntry {\nn += 1\n", 300) + Repeat("if n == 7 { break }\n} {last} { n += 1 }\n}\n", 300),
            _ => $"try {{\n{Repeat("if n == 2 { break }\n", 3_000)}}} {{last}} {{\n{Repeat("n += 1\n", 3_000)}}}\n",
        };

        AssertTakesAboutAsLong(statements.Replace("{last}", "finally", StringComparison.Ordinal), statements.Replace("{last}", "catch", StringComparison.Ordinal));
    }

    /// <summary>
    /// The binder looks at what each block of a <c>try</c> changes, but only once at the parts that are in several of them. Looking at them
    /// again for each takes about ten times as long here, or more.
    /// </summary>
    [Theory]
    [InlineData("try {\nn += 1\n", "} catch { n += 1 }\n")]
    [InlineData("try {\nn += 1\n", "} finally { n += 1 }\n")]
    [InlineData("try {\nn += 1\n} catch {\n", "} finally { }\n")]
    [InlineData("try {\nn += 1\n} finally {\n", "}\n")]
    public void TriesInEachOther_TakeLinearTime(string start, string end)
        => AssertTakesAboutAsLong(Repeat(start, 2_000) + Repeat(end, 2_000), Repeat("if n > 0 {\nn += 1\n", 2_000) + Repeat("} else { n += 1 }\n", 2_000));

    /// <summary>
    /// A function whose return type is inferred in between is searched for changes too. What was found in the code around the call is
    /// still known after that.
    /// </summary>
    [Fact]
    public void TriesInEachOther_WithInferredFunctions_TakeLinearTime()
    {
        const int Count = 2_000;
        var functions = string.Concat(Enumerable.Range(0, Count).Select(static i => $"func G{i}() = try {{ 1 }} catch {{ 2 }}\n"));

        AssertTakesAboutAsLong(Nested("try", "catch"), Nested("if n > 0", "else"), functions);

        static string Nested(string start, string last)
            => string.Concat(Enumerable.Range(0, Count).Select(i => $"{start} {{\nn += G{i}()\n")) + Repeat($"}} {last} {{ n += 1 }}\n", Count);
    }

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    /// <summary>
    /// Asserts that the phases before the emitter take about as long for a loop with <paramref name="statements"/> as for one with
    /// <paramref name="others"/>, both in a program that also has <paramref name="functions"/>.
    /// </summary>
    private static void AssertTakesAboutAsLong(string statements, string others, string functions = "")
    {
        AssertTakesAboutAsLong(() => TimeOf(statements), () => TimeOf(others));

        // The test of 't' proves nothing for a 'var', and is remembered for the note of an error.
        double TimeOf(string statements)
        {
            var source = $"func F(s: String?) {{\nvar n = 0\nvar t = s\nif t == null {{ return }}\nwhile n < 9 {{\n{statements}}}\n}}\nfunc Main() {{ }}\n{functions}";
            var time = System.Diagnostics.Stopwatch.StartNew();
            BinderTestHelper.AssertNoDiagnostics(source);
            return time.Elapsed.TotalSeconds;
        }
    }

    /// <summary>
    /// Asserts that <paramref name="time"/> is about as long as <paramref name="other"/>. Each time depends on the computer, so they are
    /// compared, and again if something has disturbed them.
    /// </summary>
    private static void AssertTakesAboutAsLong(Func<double> time, Func<double> other)
    {
        var ratio = Nesting.RunWithEnoughStack(() =>
        {
            // The first one also compiles the methods, and reads the .NET types if it needs them.
            other();
            var ratio = double.PositiveInfinity;
            for (var attempt = 0; attempt < 5 && ratio > 5; attempt++)
                ratio = time() / other();
            return ratio;
        });

        Assert.InRange(ratio, 0, 5);
    }
}
