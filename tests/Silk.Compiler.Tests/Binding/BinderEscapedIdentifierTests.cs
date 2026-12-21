using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// A name in backticks is the same name as the one without them.
/// </summary>
public sealed class BinderEscapedIdentifierTests
{
    [Theory]
    [InlineData("count", "`count`")]
    [InlineData("`count`", "count")]
    public void Name_IsTheSameVariableWithOrWithoutBackticks(string declared, string used)
    {
        var statements = BindMainBody($"""
            let {declared} = 1
            let copy = {used}
            """);

        var declaration = Assert.IsType<BoundVariableDeclaration>(statements[0]);
        var copy = Assert.IsType<BoundVariableDeclaration>(statements[1]);
        Assert.Equal("count", declaration.Variable.Name);
        Assert.Same(declaration.Variable, Assert.IsType<BoundVariableExpression>(copy.Initializer).Variable);
    }

    [Fact]
    public void DeclaringANameWithAndWithoutBackticks_IsADuplicate()
    {
        var diagnostic = AssertSingleError("""
            func Main() {
                let count = 1
                let `count` = 2
            }
            """, DiagnosticDescriptors.Binder.DuplicateSymbol, line: 3, column: 9);

        Assert.Equal("A symbol named 'count' is already defined in this scope", diagnostic.Message);
    }

    [Fact]
    public void NamedArgument_InBackticks_BindsToItsParameter()
    {
        var program = AssertNoDiagnostics("""
            func Describe(`object`: Int, scale: Int): Int = `object` * scale

            func Main() {
                Describe(scale: 2, `object`: 1)
            }
            """);

        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(MainOf(program).Body.Statements));
        var call = Assert.IsType<BoundCallExpression>(statement.Expression);
        Assert.Equal(["object", "scale"], call.Function.Parameters.Select(p => p.Name));
    }

    [Theory]
    [InlineData("Print(`class`)", "The name 'class' does not exist in the current context")]
    [InlineData("`class`()", "The function 'class' does not exist")]
    [InlineData("let x: `class` = 1", "The type 'class' could not be found")]
    [InlineData("Print(`object`: 1)", "'Print' has no parameter named 'object'")]
    [InlineData("while true { break@`for` }", "There is no enclosing loop labeled 'for'")]
    public void UndefinedName_IsQuotedWithoutItsBackticks(string statement, string message)
    {
        var (_, diagnostics, _) = Analyze($"func Main() {{\n{statement}\n}}");

        Assert.Equal(message, Assert.Single(diagnostics).Message);
    }

    [Fact]
    public void UsesOfAMalformedName_FindItsDeclaration()
    {
        AssertOnlySyntaxErrors("""
            func Main() {
                let `class = 1
                let `my var` = 2
                let `` = 3
                Print(`class` + `my var` + ``)
            }
            """);
    }
}
