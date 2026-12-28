using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Analysis;

/// <summary>
/// Reachability and definite assignment around <c>throw</c> (rules 3.11.1, 6.7.2 and 6.28).
/// </summary>
public sealed class ExceptionFlowTests
{
    private static void AssertIn(string statements, params string[] expected)
        => AssertErrors($"func F(c: Bool): Int {{\n{statements}\n}}\nfunc Main() {{ }}", expected);

    [Theory]
    [InlineData("throw FormatException()")]
    [InlineData("if c { return 1 } else { throw FormatException() }")]
    [InlineData("if c { throw FormatException() }", "SILK2010 1:6: Function 'F' must return a value of type 'Int'")]
    public void EndOfAFunction_IsReachedThroughABlockThatCompletes(string statements, params string[] expected) => AssertIn(statements, expected);

    [Theory]
    [InlineData("throw FormatException()\nPrint(1)", "3:1")]
    public void CodeAfterAJump_IsReportedAsUnreachable(string statements, string position)
    {
        var (_, diagnostics, text) = Analyze($"func F(): Int {{\n{statements}\n}}\nfunc Main() {{ }}");
        var warning = Assert.Single(diagnostics);
        var (line, column) = text.GetLineAndColumn(warning.Span.Start);
        Assert.Equal(("SILK2032", position), (warning.Descriptor.Id, $"{line}:{column}"));
    }

    [Theory]
    [InlineData("let x: Int; if c { x = 1 } else { throw FormatException() }; return x")]
    public void Variable_IsAssignedIfEveryBlockThatCompletesAssignsIt(string statements, params string[] expected) => AssertIn(statements, expected);
}
