using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// Conditionals and loops.
/// </summary>
public sealed partial class Binder
{
    /// <summary>
    /// Binds the condition of <c>if</c>, <c>while</c>, <c>do-while</c> or <c>when</c>,
    /// which must be a <c>Bool</c>: nothing converts to <c>Bool</c> implicitly.
    /// </summary>
    private BoundExpression BindCondition(Expression syntax)
    {
        var condition = BindExpression(syntax);
        return BindConversion(condition, TypeSymbol.Bool, () =>
            _diagnostics.Report(BindingDiagnostics.ConditionMustBeBool, syntax.Span, condition.Type.Name));
    }

    /// <summary>
    /// Binds an <c>if</c> in statement position: <c>else</c> is optional and the
    /// branches' values, if any, are discarded.
    /// </summary>
    private BoundIfExpression BindIfStatement(IfExpression syntax)
    {
        var condition = BindCondition(syntax.Condition);
        var then = BindStatementBranch((Block)syntax.ThenBranch);
        BoundExpression? @else = syntax.ElseBranch switch
        {
            IfExpression elseIf => BindIfStatement(elseIf),
            Block block => BindStatementBranch(block),
            _ => null,
        };

        return new BoundIfExpression(syntax, condition, then, @else, TypeSymbol.Unit);
    }

    /// <summary>
    /// Binds a branch whose value is not used, in its own scope.
    /// </summary>
    private BoundBlockExpression BindStatementBranch(Block block)
        => new(block, InNewScope(() => BindStatements(block)), value: null);

    private BoundWhileStatement BindWhileStatement(WhileStatement syntax)
    {
        var condition = BindCondition(syntax.Condition);
        var body = BindBlock(syntax.Body);
        return new BoundWhileStatement(syntax, condition, body);
    }

    private BoundDoWhileStatement BindDoWhileStatement(DoWhileStatement syntax)
    {
        // The body's scope closes before the condition, as for every other block.
        var body = BindBlock(syntax.Body);
        var condition = BindCondition(syntax.Condition);
        return new BoundDoWhileStatement(syntax, body, condition);
    }
}
