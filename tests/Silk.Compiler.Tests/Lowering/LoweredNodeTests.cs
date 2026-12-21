using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Lowering;

/// <summary>
/// The node types only the lowerer makes reject operands that break their invariants.
/// </summary>
public sealed class LoweredNodeTests
{
    [Fact]
    public void Concatenation_OfOneOperand_Throws()
    {
        var exception = Assert.Throws<ArgumentException>(() => new BoundConcatenationExpression(Syntax, [Literal("a")]));
        Assert.StartsWith("A concatenation has at least two operands.", exception.Message);
        Assert.Equal("operands", exception.ParamName);
    }

    [Fact]
    public void Concatenation_OfADefaultArray_Throws()
    {
        var exception = Assert.Throws<ArgumentException>(() => new BoundConcatenationExpression(Syntax, default));
        Assert.StartsWith("A concatenation has at least two operands.", exception.Message);
        Assert.Equal("operands", exception.ParamName);
    }

    [Fact]
    public void Concatenation_OfAValueThatIsNotAString_Throws()
    {
        var exception = Assert.Throws<ArgumentException>(
            () => new BoundConcatenationExpression(Syntax, [Literal("a"), new BoundLiteralExpression(Syntax, ConstantValue.Create(1))]));
        Assert.StartsWith("A concatenation operand is of type 'Int', not 'String'.", exception.Message);
        Assert.Equal("operands", exception.ParamName);
    }

    [Fact]
    public void TypeTest_OfAValueType_Throws()
        => AssertNotAnObject(() => new BoundTypeTestExpression(Syntax, One, TypeSymbol.Any));

    [Fact]
    public void Cast_OfAValueType_Throws()
        => AssertNotAnObject(() => new BoundCastExpression(Syntax, One, TypeSymbol.Bool));

    [Fact]
    public void Coalesce_OfAValueThatIsNotAString_Throws()
    {
        var left = Assert.Throws<ArgumentException>(() => new BoundCoalesceExpression(Syntax, One, Literal("a")));
        Assert.StartsWith("The operand is of type 'Int', not 'String'.", left.Message);
        Assert.Equal("left", left.ParamName);

        var right = Assert.Throws<ArgumentException>(() => new BoundCoalesceExpression(Syntax, Literal("a"), One));
        Assert.StartsWith("The operand is of type 'Int', not 'String'.", right.Message);
        Assert.Equal("right", right.ParamName);
    }

    private static void AssertNotAnObject(Func<BoundExpression> create)
    {
        var exception = Assert.Throws<ArgumentException>(create);
        Assert.StartsWith("A value of type 'Int' is not an object.", exception.Message);
        Assert.Equal("operand", exception.ParamName);
    }

    private static BoundLiteralExpression One => new(Syntax, ConstantValue.Create(1));

    /// <summary>
    /// The syntax of a string literal, which the nodes only carry.
    /// </summary>
    private static SyntaxNode Syntax { get; } = SyntaxOfALiteral();

    private static BoundLiteralExpression Literal(string value) => new(Syntax, ConstantValue.Create(value));

    private static SyntaxNode SyntaxOfALiteral()
    {
        var declaration = Assert.IsType<BoundVariableDeclaration>(MainOf(AssertNoDiagnostics("func Main() { let s = \"a\" }")).Body.Statements[0]);
        return Assert.IsAssignableFrom<SyntaxNode>(declaration.Initializer!.Syntax);
    }
}
