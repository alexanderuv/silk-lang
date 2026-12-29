using System.Globalization;
using Silk.Compiler.Tests.Helpers;
using static Silk.Compiler.Tests.Helpers.NestedProgram;

namespace Silk.Compiler.Tests;

/// <summary>
/// Functions whose return types are inferred from one another, which nest in the binder but not in the
/// source: the body of each is bound inside the one that calls it.
/// </summary>
[Collection(DeepStackCollection.Name)]
public sealed class NestingInferenceTests
{
    /// <summary>
    /// A program of <paramref name="count"/> functions, each of which returns what the next one does,
    /// in <paramref name="depth"/> parentheses.
    /// </summary>
    private static string ChainOfInferredFunctions(int count, int depth)
    {
        var (open, close) = (new string('(', depth), new string(')', depth));
        var functions = Enumerable.Range(0, count).Select(i => string.Create(CultureInfo.InvariantCulture, $"func F{i}() = {open}F{i + 1}(){close}\n"));
        return string.Create(CultureInfo.InvariantCulture, $"{string.Concat(functions)}func F{count}() = 1\nfunc Main() {{ Print(F0()) }}\n");
    }

    [Fact]
    public void Compile_ReturnTypesInferredFromOneAnother_Compile()
        => Assert.Empty(Compile(ChainOfInferredFunctions(count: 3_000, depth: 0)));

    [Fact]
    public void Compile_TooManyReturnTypesInferredFromOneAnother_ReportsWhereToAnnotate()
    {
        var only = Assert.Single(Compile(ChainOfInferredFunctions(count: 60, depth: Nesting.MaxDepth / 50)));

        Assert.Equal("SILK2097", only.Descriptor.Id);
        Assert.Matches("^The return type of 'F[0-9]+' cannot be inferred because the functions that are inferred from one another nest too deeply together; add a return type annotation$", only.Message);
    }

    /// <summary>
    /// Properties are inferred like functions, and the depth of an initializer counts in the same way.
    /// </summary>
    [Fact]
    public void Compile_PropertiesInferredFromOneAnother_NestLikeFunctions()
    {
        const int depth = Nesting.MaxDepth / 3;

        Assert.Empty(Compile(ChainOfInferredProperties(count: 1_000, depth: 0)));
        Assert.Empty(Compile(ChainOfInferredProperties(count: 2, depth)));
        Assert.Equal(
            ["SILK2132 3:16: The type of 'P2' cannot be inferred because the declarations that are inferred from one another nest too deeply together; add a type annotation"],
            ErrorsOf(ChainOfInferredProperties(count: 3, depth)));
    }

    /// <summary>
    /// A function without a return type that returns something is bound where it is called, to find out whether that is a value. Its body
    /// must not take the room that an inferred type needs further down.
    /// </summary>
    [Theory]
    [InlineData("func C() = Print(#1#)")]
    [InlineData("class P { let Q = #1# }\nfunc C() { Print(P().Q) }")]
    public void Compile_DeepBodiesWithoutAReturnType_LeaveRoomForInferredOnes(string last)
    {
        string[] functions = ["func A() { return #B()# }\n", "func B() { return #C()# }\n", $"{last}\n", "func Main() { A() }\n"];
        const int depth = Nesting.MaxDepth / 3;

        Assert.Empty(Compile(WithParentheses(functions)));
        Assert.Empty(Compile(WithParentheses(functions.Reverse())));

        static string WithParentheses(IEnumerable<string> functions)
            => string.Concat(functions).Replace("#1#", $"{new string('(', depth)}1{new string(')', depth)}", StringComparison.Ordinal)
                .Replace("#B()#", $"{new string('(', depth)}B(){new string(')', depth)}", StringComparison.Ordinal)
                .Replace("#C()#", $"{new string('(', depth)}C(){new string(')', depth)}", StringComparison.Ordinal);
    }

    /// <summary>
    /// Functions on one cycle that return nothing are bound only once more when that is known, and not once for each of them. That would
    /// take about a minute here.
    /// </summary>
    [Fact]
    public void Compile_LongCycleOfFunctionsThatReturnNothing_TakesLinearTime()
    {
        const int Count = 1_000;
        var functions = Enumerable.Range(0, Count)
            .Select(static i => string.Create(CultureInfo.InvariantCulture, $"func F{i}(n: Int) {{ if (n > 1) {{ F0(n - 1) }}; return F{i + 1}(n) }}\n"));
        var source = string.Create(CultureInfo.InvariantCulture, $"{string.Concat(functions)}func F{Count}(n: Int) {{ if (n > 1) {{ F0(n - 1) }}; return Print(n) }}\nfunc Main() {{ F0(0) }}\n");
        var time = System.Diagnostics.Stopwatch.StartNew();

        Assert.Empty(Compile(source));
        Assert.InRange(time.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(20));
    }

    private static string ChainOfInferredProperties(int count, int depth)
    {
        var (open, close) = (new string('(', depth), new string(')', depth));
        var classes = Enumerable.Range(0, count)
            .Select(i => string.Create(CultureInfo.InvariantCulture, $"class C{i} {{ let P{i} = {open}C{i + 1}().P{i + 1}{close} }}\n"));
        return string.Create(CultureInfo.InvariantCulture, $"{string.Concat(classes)}class C{count} {{ let P{count} = 1 }}\nfunc Main() {{ Print(C0().P0) }}\n");
    }

    /// <summary>
    /// The binder counts no more than the parser does, so a call as deep as it can be is not too deep.
    /// </summary>
    [Theory]
    [InlineData("'if's", "Inferred()")]
    [InlineData("'else if's", " else { Inferred() }")]
    [InlineData("'when's", "Inferred()")]
    [InlineData("parentheses", "Inferred()")]
    [InlineData("additions in parentheses", "Inferred()")]
    public void Compile_CallOfAnInferredFunctionAlmostTooDeep_InfersItsReturnType(string name, string middle)
    {
        var program = All[name];

        Assert.Empty(Compile((program with { Middle = middle, After = $"{program.After}func Inferred() = 1\n" }).AlmostTooDeep));
    }

    /// <summary>
    /// Three bodies as deep as a third of the limit allows are too deep together, and two are not.
    /// </summary>
    [Fact]
    public void Compile_DeepBodiesInferredFromOneAnother_AddUp()
    {
        const int depth = Nesting.MaxDepth / 3;

        Assert.Empty(Compile(ChainOfInferredFunctions(count: 2, depth)));
        Assert.Equal(
            ["SILK2097 3:6: The return type of 'F2' cannot be inferred because the functions that are inferred from one another nest too deeply together; add a return type annotation"],
            ErrorsOf(ChainOfInferredFunctions(count: 3, depth)));
    }
}
