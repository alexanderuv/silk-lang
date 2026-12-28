namespace Silk.Compiler.Tests.Emit;

/// <summary>
/// The IL of <c>throw</c>.
/// </summary>
public sealed class EmitterExceptionTests
{
    [Fact]
    public void Throw_IsOneInstruction()
        => ILReader.AssertContainsRun(ILReader.MainBody("throw FormatException()"), "newobj FormatException::.ctor", "throw");
}
