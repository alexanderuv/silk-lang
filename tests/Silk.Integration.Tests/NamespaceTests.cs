using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Types and values live in separate namespaces, so a function or local can share a
/// type's name while annotations still name the type.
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

    [Fact]
    public async Task LocalNamedLikeAType_LeavesTheTypeToAnnotations()
    {
        await AssertRunsAsync("""
            func Main() {
                let String = 2
                if (String > 1) {
                    let text: String = "two"
                    Print("$text is $String")
                }
            }
            """, """
            two is 2

            """);
    }
}
