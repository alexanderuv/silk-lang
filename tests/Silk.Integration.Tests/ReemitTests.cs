using System.Collections.Immutable;
using Silk.Compiler;
using Silk.Compiler.Emit;
using Silk.Testing;
using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Emitting does not change the bound program, so one program can be emitted more than once.
/// </summary>
/// <remarks>
/// This checks the observable behavior. The guard against emitter state moving back into
/// symbols is <c>SymbolTests.VariableSymbol_HasNoSettableProperties</c>: emitter state written
/// into a symbol would be rewritten with the same values on each emit, so this test alone would
/// still pass.
/// </remarks>
public sealed class ReemitTests
{
    // Locals in two functions, in sibling blocks and in a loop, so slots are assigned
    // per method and per declaration.
    private const string Source = """
        func SumTo(n: Int): Int {
            var sum = 0
            for i in 1...n { sum += i }
            return sum
        }

        func Main() {
            let total = SumTo(4)
            if total > 5 {
                let message = "big"
                Print(message)
            } else {
                let other = 0
                Print(other)
            }
            var i = 2
            while i > 0 {
                Print(i)
                i = i - 1
            }
            Print(total)
        }
        """;

    [Fact]
    public async Task SameLoweredProgram_EmittedTwice_BothRun()
    {
        var program = Lower(Source);
        var core = TestReferences.LoadCore(CompilationOptions.Default);
        var first = new Emitter(program, "program", core).Emit();
        var second = new Emitter(program, "program", core).Emit();

        Assert.Equal(first.ToArray(), second.ToArray());
        ImmutableArray<byte>[] images = [first, second];
        foreach (var image in images)
        {
            var result = await RunImageAsync(image);
            Assert.Null(result.Exception);
            Assert.Equal(0, result.ExitCode);
            Assert.Equal("big\n2\n1\n10\n", result.Output);
        }
    }
}
