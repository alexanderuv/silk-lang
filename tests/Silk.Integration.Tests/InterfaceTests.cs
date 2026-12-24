using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// Interfaces of the program and the classes that implement them (rules 4.7.1, 4.9 to 4.10.3).
/// </summary>
public sealed class InterfaceTests
{
    /// <summary>
    /// A call through an interface runs the member of the object's own class. One member can implement those of two
    /// interfaces.
    /// </summary>
    [Fact]
    public Task CallThroughAnInterface_RunsTheMemberOfTheClass()
        => AssertRunsAsync(
            """
            interface Shape { func Area(): Double; func Name(): String }
            interface Named { func Name(): String }
            class Square(let Side: Double) : Shape, Named {
                override func Area(): Double = Side * Side
                override func Name(): String = "square"
            }
            func Main() {
                let square = Square(2.0)
                let shape: Shape = square
                let named: Named = square
                Print("${shape.Name()} ${shape.Area()} ${named.Name()} ${square.Name()}")
            }
            """,
            "square 4 square square\n");
}
