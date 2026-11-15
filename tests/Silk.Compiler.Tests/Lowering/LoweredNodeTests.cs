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
    public void ConvertToString_OfAString_Throws()
        => AssertConvertToStringThrows(Literal("a"), "String");

    [Fact]
    public void ConvertToString_OfABool_Throws()
        => AssertConvertToStringThrows(new BoundLiteralExpression(Syntax, ConstantValue.Create(true)), "Bool");

    private static void AssertConvertToStringThrows(BoundExpression operand, string typeName)
    {
        var exception = Assert.Throws<ArgumentException>(() => new BoundConvertToStringExpression(Syntax, operand));
        Assert.StartsWith($"A value of type '{typeName}' does not convert with the invariant culture.", exception.Message);
        Assert.Equal("operand", exception.ParamName);
    }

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
