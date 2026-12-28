using static Silk.Testing.ProgramRunner;

namespace Silk.Integration.Tests;

/// <summary>
/// The errors about a value of another type that give no advice how to convert it, because any would be a guess or lead to another error.
/// The advice of the others is in the catalog of <see cref="HintTests"/>.
/// </summary>
public sealed class ConversionAdviceTests
{
    private static string InTest(string statement)
        => $"func Test(n: Int, u: UInt32, f: Float, c: Char, b: Bool, ni: Int?, nl: Long?) {{\n{statement}\n}}\nfunc Main() {{ }}";

    /// <summary>A literal that does not fit the type has no conversion to it.</summary>
    [Theory]
    [InlineData("let x: Int = 5000000000L", "Cannot implicitly convert type 'Long' to 'Int' because the conversion could lose data")]
    [InlineData("let x: UInt32 = -1L", "Cannot implicitly convert type 'Long' to 'UInt32' because the conversion could lose data")]
    [InlineData("300 as UInt8", "'as' does not convert numbers")]
    public void LiteralThatDoesNotFit_HasNoAdvice(string statement, string expected)
        => Assert.Equal(expected, Assert.Single(CompileWithErrors(InTest(statement)).Diagnostics).Message);

    /// <summary>What is meant is not known, or no conversion is a single member.</summary>
    [Theory]
    [InlineData("let x: Int = \"5\"")]
    [InlineData("let x: Char = \"ab\"")]
    [InlineData("let x: Char = \"\"")]
    [InlineData("let x: Int = b")]
    [InlineData("let x: String = ni")]
    [InlineData("let x: Decimal = nl")]
    [InlineData("Print(c + c)")]
    [InlineData("Print(c + f)")]
    [InlineData("var x = c; x += 1")]
    [InlineData("n is String")]
    [InlineData("var x = 5L; Int.TryParse(\"12\", &x)")]
    [InlineData("var x: Double = 5; Int.TryParse(\"12\", &x)")]
    [InlineData("var x = 5; Long.TryParse(\"12\", &x)")]
    [InlineData("var x = ni; x += u")]
    public void OtherMismatch_HasNoNote(string statement)
        => Assert.Empty(Assert.Single(CompileWithErrors(InTest(statement)).Diagnostics).Notes);
}
