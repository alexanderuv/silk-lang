using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// A program's top-level functions sit at a lookup level inside the built-ins: one that
/// shares a built-in's name takes the calls it applies to and leaves the rest to the built-in.
/// </summary>
public sealed class LevelledLookupTests
{
    [Fact]
    public async Task UserFunctionSharingABuiltInsName_TakesOnlyTheCallsItAppliesTo()
    {
        await AssertRunsAsync("""
            func Print(value: Int) {
                Print("int: $value")
            }

            func Main() {
                Print(1)
                Print("text")
                Print(2.5)
                let n: Int = 3
                Print(n)
                Print(true)
            }
            """, """
            int: 1
            text
            2.5
            int: 3
            true

            """);
    }

    [Fact]
    public async Task LocalSharingAFunctionsName_HidesNoFunction()
    {
        await AssertRunsAsync("""
            func Print(value: Int) {
                Print("int: $value")
            }

            func Main() {
                let Print = 3
                Print("hi")
                Print(Print)
            }
            """, """
            hi
            int: 3

            """);
    }
}
