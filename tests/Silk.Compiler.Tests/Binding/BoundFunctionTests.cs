using Silk.Compiler.Binding;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <see cref="BoundFunction"/> holds one default and one default constant per parameter.
/// </summary>
public sealed class BoundFunctionTests
{
    [Fact]
    public void Binder_RecordsTheConstantOfEachDefault()
    {
        var function = AssertNoDiagnostics("""
            func F(a: Int, b: Long = 1, c: String = "" + "q") { }
            func Main() { }
            """).Functions[0];

        Assert.Equal([null, 1L, null], function.DefaultConstants.Select(static constant => constant?.BoxedValue));
    }

    [Theory]
    [InlineData(1, 2, "defaults", "A function has one default entry per parameter.")]
    [InlineData(2, 1, "defaultConstants", "A function has one default constant entry per parameter.")]
    public void Function_WithoutOneEntryPerParameter_Throws(int defaults, int constants, string parameterName, string message)
    {
        var function = AssertNoDiagnostics("""
            func F(a: Int, b: Int = 1) { }
            func Main() { }
            """).Functions[0];

        var exception = Assert.Throws<ArgumentException>(() => new BoundFunction(
            function.Symbol, function.Parameters, function.Body,
            [.. function.Defaults.Take(defaults)], [.. function.DefaultConstants.Take(constants)]));
        Assert.StartsWith(message, exception.Message);
        Assert.Equal(parameterName, exception.ParamName);
    }

    [Fact]
    public void Function_WithADefaultConstantButNoDefault_Throws()
    {
        var function = AssertNoDiagnostics("""
            func F(a: Int, b: Int = 1) { }
            func Main() { }
            """).Functions[0];

        var exception = Assert.Throws<ArgumentException>(() => new BoundFunction(
            function.Symbol, function.Parameters, function.Body, function.Defaults, [ConstantValue.Create(0), ConstantValue.Create(1)]));
        Assert.StartsWith("Parameter 0 has a default constant but no default.", exception.Message);
        Assert.Equal("defaultConstants", exception.ParamName);
    }
}
