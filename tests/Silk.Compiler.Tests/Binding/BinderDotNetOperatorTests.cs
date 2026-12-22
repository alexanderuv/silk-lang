using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// Which error an operator on a value of a .NET type is: one that the type defines is not yet
/// supported, and any other is not defined.
/// </summary>
public sealed class BinderDotNetOperatorTests
{
    [Theory]
    [InlineData("TimeSpan.Zero + TimeSpan.Zero", 27)]
    [InlineData("2 * TimeSpan.Zero", 15)]
    [InlineData("-TimeSpan.Zero", 13)]
    public void OperatorThatTheTypeDefines_IsNotYetSupported(string expression, int column)
    {
        var diagnostic = AssertSingleError($"func Main() {{\n    let x = {expression}\n}}", DiagnosticDescriptors.Binder.UnsupportedConstruct, 2, column);

        Assert.Equal("An operator of a .NET type is not yet supported by the compiler", diagnostic.Message);
    }

    [Theory]
    [InlineData("TimeSpan.Zero + \"a\"", 27, "TimeSpan", "String")]
    [InlineData("DayOfWeek.Monday + \"b\"", 30, "DayOfWeek", "String")]
    [InlineData("Object() + 1", 22, "Any", "Int")]
    public void BinaryOperatorThatNoTypeDefines_CannotBeApplied(string expression, int column, string left, string right)
    {
        var diagnostic = AssertSingleError($"func Main() {{\n    let x = {expression}\n}}", DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 2, column);

        Assert.Equal($"Operator '+' cannot be applied to operands of type '{left}' and '{right}'", diagnostic.Message);
    }

    [Fact]
    public void UnaryOperatorThatTheTypeDoesNotDefine_CannotBeApplied()
    {
        var diagnostic = AssertSingleError("func Main() {\n    let x = !Object()\n}", DiagnosticDescriptors.Binder.UndefinedUnaryOperator, 2, 13);

        Assert.Equal("Operator '!' cannot be applied to an operand of type 'Any'", diagnostic.Message);
    }
}
