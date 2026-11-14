using Silk.Compiler.Diagnostics;
using static Silk.Integration.Tests.ProgramRunner;

namespace Silk.Integration.Tests;

public sealed class NamedArgumentTests
{
    [Fact]
    public async Task PositionalAndNamedArguments_RunInParameterOrder()
    {
        await AssertRunsAsync("""
            func Greet(name: String, greeting: String): String = "$greeting, $name!"

            func Describe(label: String, count: Int, unit: String): String = "$label: $count $unit"

            func Main() {
                Print(Greet("Bob", greeting: "Hi"))
                Print(Greet(name: "Ann", greeting: "Hello"))
                Print(Describe("Apples", count: 3, unit: "kg"))
                Print(Describe(label: "Pears", 5, unit: "g"))
                Print(value: Greet("Cy", "Hey"))
            }
            """, """
            Hi, Bob!
            Hello, Ann!
            Apples: 3 kg
            Pears: 5 g
            Hey, Cy!

            """);
    }

    [Fact]
    public void UnknownArgumentName_ProducesNoAssembly()
    {
        var (diagnostics, source) = CompileWithErrors("""
            func Greet(name: String, greeting: String): String = "$greeting, $name!"
            func Main() {
                Print(Greet("Bob", salutation: "Hi"))
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticDescriptors.Binder.UnknownArgumentName, diagnostic.Descriptor);
        Assert.Equal((3, 24), source.GetLineAndColumn(diagnostic.Span.Start));
    }
}
