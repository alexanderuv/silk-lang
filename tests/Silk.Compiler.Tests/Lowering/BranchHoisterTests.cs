using Silk.Compiler.Binding;
using Silk.Compiler.Lowering;
using Silk.Testing;
using static Silk.Compiler.Tests.Binding.BinderTestHelper;

namespace Silk.Compiler.Tests.Lowering;

/// <summary>
/// <see cref="BranchHoister"/> stores what is evaluated before a <c>try</c> in locals (runtime semantics 10.14).
/// </summary>
public sealed class BranchHoisterTests
{
    private const string Before = "let a = \"a b\".Split(\" \"); var n = 1; ";

    /// <summary>
    /// The locals are declared in the order of the source, right where the operands were.
    /// </summary>
    [Theory]
    [InlineData("let x = n + try { 2 } catch { 3 }", "variable", "try")]
    [InlineData("let x = 4 + try { 2 } catch { 3 }", "try")]
    [InlineData("let x = \"${n}${a[0]}${try { 2 } catch { 3 }}${n}\"", "call", "coalesce", "call")]
    [InlineData("a[n] = try { \"c\" } catch { \"d\" }", "variable", "variable", "try")]
    [InlineData("a[try { 0 } catch { 1 }] = \"c\"", "variable", "try")]
    public void OperandsUpToTheTry_AreDeclaredInOrder(string statement, params string[] stored)
    {
        var nodes = LoweredTree.Nodes(Rewrite(Before + statement));

        Assert.Equal(stored, nodes.OfType<BoundVariableDeclaration>().Where(static node => node.Variable.Name == "<value>").Select(static node => KindOf(node.Initializer!)));
        Assert.Equal(nodes.Count, nodes.Distinct(ReferenceEqualityComparer.Instance).Count());

        static string KindOf(BoundExpression value) => value switch
        {
            BoundVariableExpression => "variable",
            BoundTryExpression => "try",
            BoundCallExpression => "call",
            BoundCoalesceExpression => "coalesce",
            _ => value.GetType().Name,
        };
    }

    /// <summary>
    /// An element whose index has a <c>try</c> can still be assigned, passed by reference or changed.
    /// </summary>
    [Fact]
    public void ElementWithATryInItsIndex_StaysAPlace()
    {
        var element = Assert.Single(LoweredTree.Nodes(Rewrite(Before + "let x = a[try { 0 } catch { 1 }]")).OfType<BoundElementExpression>());

        Assert.True(element.IsPlace);
        Assert.Equal(2, Assert.IsType<BoundBlockExpression>(element.Array).Statements.Count);
        Assert.IsType<BoundVariableExpression>(element.Index);
    }

    /// <summary>
    /// Nothing is stored for a <c>try</c> that comes first, or that runs only sometimes, or without one.
    /// </summary>
    [Theory]
    [InlineData("let x = n + n * 2; a[n] = \"${n}\" + a[0]; let y = n == 1 && a[0] == a[1]")]
    [InlineData("let x = (try { 2 } catch { 3 }) + n")]
    [InlineData("let x = n == 1 && try { true } catch { false }")]
    [InlineData("let x = n == 1 ? try { 1 } catch { 2 } : 3")]
    public void BodyThatNeedsNoLocals_StaysTheSame(string statements)
    {
        var lowered = Lower(Before + statements);

        Assert.Same(lowered.MainFunction!.Body, BranchHoister.Rewrite(lowered).MainFunction!.Body);
    }

    private static LoweredProgram Rewrite(string statements) => BranchHoister.Rewrite(Lower(statements));

    private static LoweredProgram Lower(string statements) => Lowerer.Lower(AssertNoDiagnostics($"func Main() {{ {statements} }}"));
}
