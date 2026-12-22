using Silk.Testing;

namespace Silk.Integration.Tests;

/// <summary>
/// Programs that nest deeply run, and one that nests too deeply is reported.
/// </summary>
public sealed class NestingTests
{
    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    [Fact]
    public Task DeepArgumentsAndConditionals_Run()
        => ProgramRunner.AssertRunsAsync($$"""
            func Next(value: Int): Int = value + 1

            func Main() {
                var depth = 0
                {{Repeat("if depth >= 0 { depth = depth + 1; ", 300)}}Print(depth){{Repeat(" }", 300)}}
                Print({{Repeat("Next(", 300)}}0{{Repeat(")", 300)}})
            }
            """, "300\n300\n");

    [Fact]
    public void ChainThatIsTooLong_IsReportedAtItsStart()
        => ProgramRunner.AssertDiagnostics($$"""
            func Main() {
                let s = System.Text.StringBuilder(){{Repeat(".Append(1)", 100_000)}}
            }
            """, "SILK1021 2:13: The expression is too long or nested too deeply to compile");
}
