using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// String templates and <c>String + value</c> concatenation.
/// </summary>
public sealed class BinderStringTests
{
    [Fact]
    public void Template_BindsTextAndInterpolatedParts()
    {
        var template = Assert.IsType<BoundStringTemplateExpression>(
            BindLastInitializer("let name = \"Silk\"\nlet s = \"Hi $name, ${1 + 2}!\""));

        Assert.Same(TypeSymbol.String, template.Type);
        Assert.Collection(template.Parts,
            p => Assert.Equal("Hi ", Assert.IsType<BoundLiteralExpression>(p).Value.BoxedValue),
            p => Assert.IsType<BoundVariableExpression>(p),
            p => Assert.Equal(", ", Assert.IsType<BoundLiteralExpression>(p).Value.BoxedValue),
            p => Assert.Same(TypeSymbol.Int, Assert.IsType<BoundBinaryExpression>(p).Type),
            p => Assert.Equal("!", Assert.IsType<BoundLiteralExpression>(p).Value.BoxedValue));
    }

    [Theory]
    [InlineData("\"n=\" + 5", "Int")]
    [InlineData("\"ok=\" + true", "Bool")]
    [InlineData("\"a\" + \"b\"", "String")]
    public void StringPlusAnyValue_IsConcatenation(string expression, string rightType)
    {
        var binary = Assert.IsType<BoundBinaryExpression>(BindLastInitializer($"let s = {expression}"));

        Assert.Equal(BoundBinaryOperatorKind.StringConcatenation, binary.Operator.Kind);
        Assert.Equal(rightType, binary.Operator.RightType.Name);
        Assert.Same(TypeSymbol.String, binary.Type);
    }

    [Fact]
    public void ValuePlusString_ReportsUndefinedOperator()
    {
        var d = AssertSingleError("""
            func Main() {
                let s = 5 + "x"
            }
            """, DiagnosticDescriptors.Binder.UndefinedBinaryOperator, 2, 15);
        Assert.Equal("Operator '+' cannot be applied to operands of type 'Int' and 'String'", d.Message);
    }

    [Fact]
    public void InterpolatingUnit_ReportsNoValue()
    {
        AssertSingleError("""
            func Main() {
                let s = "x=${Print("a")}"
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 2, 18);
    }

    [Fact]
    public void ConcatenatingUnit_ReportsNoValue()
    {
        AssertSingleError("""
            func Main() {
                let s = "x=" + Print("a")
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 2, 20);
    }

    [Fact]
    public void InterpolatingUndefinedName_ReportsUndefinedIdentifier()
    {
        AssertSingleError("""
            func Main() {
                let s = "x=$nope"
            }
            """, DiagnosticDescriptors.Binder.UndefinedIdentifier, 2, 16);
    }
}
