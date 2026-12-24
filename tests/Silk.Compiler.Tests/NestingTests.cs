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
}
