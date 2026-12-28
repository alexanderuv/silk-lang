using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>throw</c>, and <c>try</c> with <c>catch</c>, compiled and executed.
/// </summary>
public sealed class ExceptionTests
{
    /// <summary>
    /// The code after a <c>throw</c>, and after each call that it ends, does not run.
    /// </summary>
    [Fact]
    public async Task Throw_EndsEveryCallThatDoesNotCatch()
    {
        var result = await RunAsync("""
            open class ParseError(let Line: Int, message: String) : Exception(message)

            func Descend(depth: Int): Int {
                if depth == 0 {
                    throw ParseError(7, "too deep")
                }
                let below = Descend(depth - 1)
                Print("not here")
                return below
            }

            func Main() {
                Print("start")
                Print(Descend(3))
            }
            """);

        Assert.Equal("start\n", result.Output);
        Assert.Equal(("ParseError", "too deep"), (result.Exception?.GetType().Name, result.Exception?.Message));
    }

    [Theory]
    [InlineData("Create()")]
    [InlineData("held")]
    [InlineData("parameter")]
    [InlineData("Holder().Held")]
    [InlineData("parameter.InnerException!!")]
    [InlineData("if parameter.Message == \"\" { FormatException() } else { held }")]
    [InlineData("parameter.Message == \"\" ? FormatException() : TimeoutException(\"thrown\")")]
    public async Task Operand_CanBeAnyExpressionThatIsAnException(string operand)
    {
        var result = await RunAsync($$"""
            class Holder {
                let Held: Exception = Exception("thrown")
            }

            func Create(): TimeoutException = TimeoutException("thrown")

            func Throw(parameter: Exception) {
                let held = Exception("thrown")
                throw {{operand}}
            }

            func Main() {
                Throw(Exception("thrown", Exception("thrown")))
            }
            """);

        Assert.Equal("thrown", result.Exception?.Message);
    }

    [Fact]
    public async Task Jumps_LeaveBothBlocksForTheirLoop()
        => await AssertRunsAsync("""
            func Run(last: Int) {
                var i = 0
                do {
                    i++
                    try {
                        if i == 2 {
                            continue
                        }
                        while true {
                            if i > 0 {
                                break
                            }
                        }
                        Int.Parse("x")
                    } catch {
                        if i == last {
                            return
                        }
                        for k in 1...3 {
                            if k == 2 {
                                continue
                            }
                            Print("$i $k")
                        }
                        continue
                    }
                } while i < 4
                Print("end")
            }

            func Main() {
                Run(3)
                Run(5)
            }
            """, "1 1\n1 3\n1 1\n1 3\n3 1\n3 3\n4 1\n4 3\nend\n");

    [Fact]
    public async Task Try_WorksInTheMembersOfATypeAndItsConstructors()
        => await AssertRunsAsync("""
            class Reader {
                var Value: Int
                init(text: String) {
                    try {
                        Value = Int.Parse(text)
                        if Value == 5 {
                            return
                        }
                    } catch {
                        Value = -1
                    }
                    Print("read")
                }
            }

            struct Counter(var Count: Int) {
                mutating func Fail(): Int {
                    try {
                        Count += 1
                        throw TimeoutException()
                    } catch {
                        Count += 10
                        return Count
                    }
                }
            }

            func Main() {
                Print(Reader("5").Value)
                Print(Reader("x").Value)
                var counter = Counter(0)
                Print(counter.Fail())
                Print(counter.Count)
            }
            """, "5\nread\n-1\n11\n11\n");

    [Fact]
    public async Task Try_WorksInTheBranchesOfAStatement()
        => await AssertRunsAsync("""
            func Show(n: Int) {
                when n {
                    1 -> throw FormatException()
                    2 -> try {
                        throw TimeoutException()
                    } catch {
                        Print("two")
                    }
                    else -> Print("else")
                }
            }

            func Main() {
                for n in 1...3 {
                    try {
                        Show(n)
                    } catch {
                        Print("one")
                    }
                }
            }
            """, "one\ntwo\nelse\n");
}
