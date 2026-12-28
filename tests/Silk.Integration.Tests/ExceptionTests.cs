using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// <c>throw</c>, compiled and executed.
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
}
