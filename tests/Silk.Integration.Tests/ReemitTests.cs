using Silk.Compiler;
using Silk.Compiler.Emit;
using static Silk.Integration.Tests.ProgramRunner;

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
        var first = Path.Combine(Path.GetTempPath(), $"silk_{Guid.NewGuid():N}.dll");
        var second = Path.Combine(Path.GetTempPath(), $"silk_{Guid.NewGuid():N}.dll");
        try
        {
            Assert.Empty(new Emitter(program, "program", TargetFramework.Net10).Emit(first));
            Assert.Empty(new Emitter(program, "program", TargetFramework.Net10).Emit(second));

            Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(second));
            string[] paths = [first, second];
            foreach (var path in paths)
            {
                var result = await RunAssemblyAsync(path);
                Assert.Empty(result.Error);
                Assert.Equal(0, result.ExitCode);
                Assert.Equal("big\n2\n1\n10\n", result.Output);
            }
        }
        finally
        {
            DeleteOutputs(first);
            DeleteOutputs(second);
        }
    }
}
