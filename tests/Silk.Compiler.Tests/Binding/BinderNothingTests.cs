using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// The <c>Nothing</c> type: the type of an expression that never completes.
/// </summary>
public sealed class BinderNothingTests
{
    [Fact]
    public void Nothing_ConvertsImplicitlyToEveryType()
    {
        Assert.Equal("Nothing", TypeSymbol.Nothing.Name);
        foreach (var type in TypeSymbol.BuiltInTypes)
            Assert.True(Conversions.IsImplicit(TypeSymbol.Nothing, type), type.Name);
        Assert.False(Conversions.IsImplicit(TypeSymbol.Int, TypeSymbol.Nothing));
    }

    [Fact]
    public void Return_HasTypeNothing()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(BindMainBody("return")));
        var ret = Assert.IsType<BoundReturnExpression>(statement.Expression);
        Assert.Equal(TypeSymbol.Nothing, ret.Type);
        Assert.Null(ret.Value);
    }

    [Fact]
    public void NothingUsedAsAValue_IsNamedInTheDiagnostic()
    {
        var d = AssertSingleError("""
            func Main() {
                Print(return)
            }
            """, DiagnosticDescriptors.Binder.ExpressionHasNoValue, 2, 11);
        Assert.Equal("An expression of type 'Nothing' does not produce a value", d.Message);
    }

    [Fact]
    public void NothingTypeAnnotation_IsNotYetSupported()
    {
        AssertSingleError("""
            func Fail(): Nothing {
                while true { }
            }
            func Main() { }
            """, DiagnosticDescriptors.Binder.UnsupportedConstruct, 1, 14);
    }

    [Fact]
    public void ReturnInsideInferredExpressionBody_CannotBeInferred()
    {
        AssertSingleError("""
            func F() = return 1
            func Main() { }
            """, DiagnosticDescriptors.Binder.ReturnTypeCannotBeInferred, 1, 12);
    }
}
