using Silk.Compiler.Diagnostics;
using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class DefaultArgumentTests
{
    [Fact]
    public async Task OmittedTrailingArgument_TakesItsDefault()
    {
        await AssertRunsAsync("""
            func Greet(name: String, greeting: String = "Hello"): String = "$greeting, $name!"

            func Main() {
                Print(Greet("Alice"))
                Print(Greet("Bob", greeting: "Hi"))
            }
            """, """
            Hello, Alice!
            Hi, Bob!

            """);
    }

    [Fact]
    public async Task Defaults_AreEvaluatedPerCall_LeftToRight_AfterThePassedArguments()
    {
        await AssertRunsAsync("""
            func Tag(text: String): String {
                Print("eval $text")
                return text
            }

            func Show(a: String, b: String = Tag("b"), c: String = Tag("c")): String = "$a $b $c"

            func Main() {
                Print(Show(Tag("a")))
                Print(Show(Tag("x"), Tag("y")))
                Print(Show(Tag("a")))
            }
            """, """
            eval a
            eval b
            eval c
            a b c
            eval x
            eval y
            eval c
            x y c
            eval a
            eval b
            eval c
            a b c

            """);
    }

    [Fact]
    public async Task DefaultsOfEveryPrimitiveType_RunThroughTheStub()
    {
        await AssertRunsAsync("""
            func F(
                a: Int = -1, b: Long = 2L, c: Double = 0.5, d: Bool = true, e: Char = 'z', f: UInt8 = 255,
                g: Float = 1.5f, h: String = "s", i: Int8 = -8, j: Int16 = -16, k: UInt16 = 16, l: UInt32 = 32,
                m: UInt64 = 64
            ): String = "$a $b $c $d $e $f $g $h $i $j $k $l $m"

            func Main() {
                Print(F())
                Print(F(7))
            }
            """, """
            -1 2 0.5 true z 255 1.5 s -8 -16 16 32 64
            7 2 0.5 true z 255 1.5 s -8 -16 16 32 64

            """);
    }

    [Fact]
    public async Task DefaultPastThe32ndParameter_UsesTheSecondMask()
    {
        var parameters = string.Join(", ", Enumerable.Range(0, 34).Select(i => $"p{i}: Int = {i}"));
        await AssertRunsAsync($$"""
            func F({{parameters}}): Int = p0 + p31 + p32 + p33

            func Main() {
                Print(F())
                Print(F(100))
                Print(F({{string.Join(", ", Enumerable.Range(0, 33).Select(i => i * 1000))}}))
            }
            """, """
            96
            196
            63033

            """);
    }

    [Fact]
    public async Task DefaultsThatNeedLoweringAndLocals_RunThroughTheStub()
    {
        await AssertRunsAsync("""
            func Yes(): Bool = true

            func Pick(label: String, n: Int = when { Yes() -> 1; else -> 2 }, m: Int = if Yes() { let y = 3; y * 10 } else { 4 }, s: String = "n${1 + 1}"): String
                = "$label $n $m $s"

            func Main() {
                Print(Pick("a"))
                Print(Pick("b", 5))
            }
            """, """
            a 1 30 n2
            b 5 30 n2

            """);
    }

    [Fact]
    public void DefaultOfTheWrongType_ProducesNoAssembly()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func Greet(name: String, greeting: String = 1): String = "$greeting, $name!"
            func Main() {
                Print(Greet("Bob"))
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.DefaultValueTypeMismatch, diagnostic.Descriptor);
        Assert.Equal((1, 45), source.GetLineAndColumn(diagnostic.Span.Start));
    }
}
