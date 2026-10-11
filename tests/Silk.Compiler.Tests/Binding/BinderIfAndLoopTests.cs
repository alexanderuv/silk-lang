using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Binding;

/// <summary>
/// <c>if</c> statements, <c>while</c> and <c>do-while</c> loops: Bool conditions and
/// block scoping.
/// </summary>
public class BinderIfAndLoopTests
{
    [Fact]
    public void IfStatement_BindsToUnitIfWithoutElse()
    {
        var statement = Assert.IsType<BoundExpressionStatement>(Assert.Single(BindMainBody("if true { Print(1) }")));
        var ifExpression = Assert.IsType<BoundIfExpression>(statement.Expression);

        Assert.Equal(TypeSymbol.Unit, ifExpression.Type);
        Assert.Equal(TypeSymbol.Bool, ifExpression.Condition.Type);
        Assert.Single(Assert.IsType<BoundBlockExpression>(ifExpression.Then).Statements);
        Assert.Null(ifExpression.Else);
    }

    [Fact]
    public void ElseIfChain_NestsAnIfInTheElseBranch()
    {
        var body = BindMainBody("""
                let x = 2
                if x == 1 { Print("one") } else if x == 2 { Print("two") } else { Print("many") }
            """);

        var outer = Assert.IsType<BoundIfExpression>(Assert.IsType<BoundExpressionStatement>(body[1]).Expression);
        var inner = Assert.IsType<BoundIfExpression>(outer.Else);
        Assert.IsType<BoundBlockExpression>(inner.Else);
    }

    [Fact]
    public void While_BindsConditionAndBody()
    {
        var body = BindMainBody("""
                var n = 3
                while n > 0 { n -= 1 }
            """);

        var loop = Assert.IsType<BoundWhileStatement>(body[1]);
        Assert.Equal(TypeSymbol.Bool, loop.Condition.Type);
        Assert.Single(loop.Body.Statements);
    }

    [Fact]
    public void DoWhile_BindsBodyAndCondition()
    {
        var loop = Assert.IsType<BoundDoWhileStatement>(Assert.Single(BindMainBody("do { Print(1) } while false")));
        Assert.Single(loop.Body.Statements);
        Assert.Equal(TypeSymbol.Bool, loop.Condition.Type);
    }

    [Theory]
    [InlineData("if 1 { }", 2, 8)]
    [InlineData("while 1 { }", 2, 11)]
    [InlineData("do { } while 1", 2, 18)]
    public void NumericCondition_IsAnError(string statement, int line, int column)
    {
        var d = AssertSingleError($$"""
            func Main() {
                {{statement}}
            }
            """, BindingDiagnostics.ConditionMustBeBool, line, column);
        Assert.Equal("A condition must be of type 'Bool', not 'Int'", d.Message);
    }

    [Fact]
    public void StringCondition_IsAnError()
    {
        var d = AssertSingleError("""
            func Main() {
                if "yes" { }
            }
            """, BindingDiagnostics.ConditionMustBeBool, 2, 8);
        Assert.Equal("A condition must be of type 'Bool', not 'String'", d.Message);
    }

    [Fact]
    public void VariableDeclaredInIfBody_IsNotVisibleAfterIt()
    {
        var d = AssertSingleError("""
            func Main() {
                if true {
                    let inner = 1
                }
                Print(inner)
            }
            """, BindingDiagnostics.UndefinedIdentifier, 5, 11);
        Assert.Equal("The name 'inner' does not exist in the current context", d.Message);
    }

    [Fact]
    public void VariableDeclaredInLoopBody_IsNotVisibleAfterIt()
    {
        AssertSingleError("""
            func Main() {
                while false {
                    let inner = 1
                }
                Print(inner)
            }
            """, BindingDiagnostics.UndefinedIdentifier, 5, 11);
    }

    [Fact]
    public void VariableDeclaredInDoWhileBody_IsNotVisibleInItsCondition()
    {
        AssertSingleError("""
            func Main() {
                do {
                    let done = true
                } while !done
            }
            """, BindingDiagnostics.UndefinedIdentifier, 4, 14);
    }

    [Fact]
    public void InnerDeclaration_MayShadowOuterOne()
    {
        AssertNoDiagnostics("""
            func Main() {
                let x = 1
                if true {
                    let x = "inner"
                    Print(x)
                }
                Print(x)
            }
            """);
    }

    [Fact]
    public void SameNameInSiblingBlocks_IsAllowed()
    {
        AssertNoDiagnostics("""
            func Main() {
                if true { let y = 1 } else { let y = 2 }
            }
            """);
    }

    [Fact]
    public void DuplicateInSameBlock_IsStillAnError()
    {
        AssertSingleError("""
            func Main() {
                if true {
                    let y = 1
                    let y = 2
                }
            }
            """, BindingDiagnostics.DuplicateSymbol, 4, 13);
    }

    [Fact]
    public void OuterVariable_IsAssignableInsideLoop()
    {
        AssertNoDiagnostics("""
            func Main() {
                var n = 0
                while n < 3 { n += 1 }
                Print(n)
            }
            """);
    }

    [Theory]
    [InlineData("let v = if true { 1 } else { 2 }")]
    [InlineData("when { true -> Print(1) }")]
    [InlineData("for i in 1...3 { }")]
    [InlineData("while true { break }")]
    [InlineData("while true { continue }")]
    public void LaterControlFlow_IsStillUnsupported(string statement)
    {
        var (program, _) = Bind($$"""
            func Main() {
                {{statement}}
            }
            """);
        Assert.Contains(program.Diagnostics, d =>
            d.Descriptor == BindingDiagnostics.UnsupportedConstruct || d.Descriptor == BindingDiagnostics.UnsupportedExpression);
    }
}
