using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// A function can share a type's name while annotations still name the type.
/// </summary>
public sealed class NamespaceTests
{
    [Fact]
    public async Task FunctionNamedLikeABuiltInType_IsDeclaredAndCalled()
    {
        await AssertRunsAsync("""
            func Int(tens: Int, ones: Int): Int = tens * 10 + ones

            func Main() {
                let size: Int = Int(4, 2)
                Print(size)
                Print(Int(0, 1) + 1)
            }
            """, """
            42
            2

            """);
    }
}
