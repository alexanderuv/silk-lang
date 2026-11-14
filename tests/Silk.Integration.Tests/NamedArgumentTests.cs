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

    private const string Traced = """
        func Text(tag: String, value: String): String {
            Print("evaluate $tag")
            return value
        }

        func Number(tag: String, value: Int): Int {
            Print("evaluate $tag")
            return value
        }

        """;

    [Fact]
    public async Task ReorderedNamedArguments_BindToTheirParameters_AndRunInSourceOrder()
    {
        await AssertRunsAsync(Traced + """
            func Describe(label: String, count: Int, unit: String = "pieces"): String = "$label: $count $unit"

            func Main() {
                Print(Describe(unit: Text("unit", "kg"), count: Number("count", 3), label: Text("label", "Apples")))
                Print(Describe(count: Number("count", 5), label: Text("label", "Pears")))
                Print(Describe("Plums", unit: Text("unit", "g"), count: 7))
            }
            """, """
            evaluate unit
            evaluate count
            evaluate label
            Apples: 3 kg
            evaluate count
            evaluate label
            Pears: 5 pieces
            evaluate unit
            Plums: 7 g

            """);
    }

    [Fact]
    public async Task ReorderedArgumentThatReturns_StopsTheArgumentsAfterIt()
    {
        await AssertRunsAsync(Traced + """
            func Pair(first: Int, second: Int): Int = first - second

            func Early(): Int {
                Pair(second: Number("second", 1), first: return 7)
            }

            func Late(): Int {
                Pair(second: return 8, first: Number("first", 1))
            }

            func Main() {
                Print(Early())
                Print(Late())
            }
            """, """
            evaluate second
            7
            8

            """);
    }

    [Fact]
    public async Task ReorderedCalls_InADefault_NestedAndInACondition_RunInSourceOrder()
    {
        await AssertRunsAsync(Traced + """
            func Pair(first: Int, second: Int): Int = first * 10 + second

            func Defaulted(value: Int = Pair(second: Number("default second", 2), first: Number("default first", 1))): Int = value

            func Main() {
                Print(Defaulted())
                Print(Pair(second: Pair(second: Number("a", 1), first: Number("b", 2)), first: Pair(second: Number("c", 3), first: Number("d", 4))))
                var n = 0
                while Pair(second: Number("loop second", n), first: Number("loop first", 0)) < 1 && n < 5 {
                    n++
                }
                Print(n)
            }
            """, """
            evaluate default second
            evaluate default first
            12
            evaluate a
            evaluate b
            evaluate c
            evaluate d
            451
            evaluate loop second
            evaluate loop first
            evaluate loop second
            evaluate loop first
            1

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
