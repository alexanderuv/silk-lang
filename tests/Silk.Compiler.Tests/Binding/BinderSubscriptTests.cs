using Silk.Compiler.Binding;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// What subscripts and omitted arguments of .NET members are bound as.
/// </summary>
public sealed class BinderSubscriptTests
{
    private const string Parts = "let parts = \"a b\".Split(' ')\n";

    private static VariableSymbol VariableOf(BoundExpression? expression) => Assert.IsType<BoundVariableExpression>(expression).Variable;

    [Fact]
    public void ArrayElement_HasTheTypeOfTheElementsAndIsAPlace()
    {
        var element = Assert.IsType<BoundElementExpression>(BindLastInitializer($"{Parts}let part = parts[1]"));

        Assert.Equal("parts", VariableOf(element.Array).Name);
        Assert.Equal(1, Assert.IsType<BoundLiteralExpression>(element.Index).Value.BoxedValue);
        Assert.Equal(TypeSymbol.String, element.Type);
        Assert.True(element.IsPlace);
        Assert.True(element.IsMutablePlace);
    }

    [Fact]
    public void ArrayElement_IsAssignedByAStatement()
    {
        var assignment = Assert.IsType<BoundElementAssignmentStatement>(BindMainBody($"{Parts}parts[1] = \"c\"")[^1]);

        Assert.Equal("parts", VariableOf(assignment.Array).Name);
        Assert.Equal("c", Assert.IsType<BoundLiteralExpression>(assignment.Value).Value.BoxedValue);
    }

    [Fact]
    public void IndexerRead_IsACallOfItsGetter()
    {
        var read = Assert.IsType<BoundCallExpression>(BindLastInitializer("let c = \"abc\"[1]"));

        Assert.Equal("get_Chars", read.Function.Name);
        Assert.True(read.Property?.IsIndexer);
        Assert.Equal(1, Assert.IsType<BoundLiteralExpression>(Assert.Single(read.Arguments)).Value.BoxedValue);
        Assert.Equal(TypeSymbol.Char, read.Type);
    }

    [Fact]
    public void IndexerAssignment_IsACallOfItsSetterWithTheValueLast()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(BindMainBody("let sb = System.Text.StringBuilder()\nsb[1] = 'c'")[^1]);

        var call = Assert.IsType<BoundCallExpression>(statement.Expression);
        Assert.Equal("set_Chars", call.Function.Name);
        Assert.Equal([1, 'c'], call.Arguments.Select(static argument => Assert.IsType<BoundLiteralExpression>(argument).Value.BoxedValue));
    }

    [Fact]
    public void OmittedArgument_FollowsTheGivenOnes()
    {
        var call = Assert.IsType<BoundCallExpression>(BindLastInitializer("let parts = \"a\".Split(',')"));

        Assert.IsType<MetadataMethod>(call.Function);
        Assert.False(call.UsesDefaults);
        Assert.Equal(2, call.Arguments.Count);
        var options = Assert.IsType<BoundTypedConstantExpression>(call.Arguments[1]);
        Assert.Equal(("StringSplitOptions", 0), (options.Type.Name, options.Value?.BoxedValue));
    }

    [Fact]
    public void OmittedArgument_KnowsItsParameter()
    {
        var call = Assert.IsType<BoundCallExpression>(
            BindLastInitializer("let parts = \"a\".Split(options: StringSplitOptions.None, separator: ',')"));
        Assert.Equal([1, 0], call.ParameterForArgument);
    }
}
