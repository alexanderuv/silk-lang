using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// <c>throw</c>.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds a <c>throw</c> that is a statement. Its operand must convert to <c>Exception</c> (rule 6.23). One that does not has been
    /// reported, and the path ends all the same.
    /// </summary>
    private BoundExpression BindThrow(ThrowExpression syntax, BindingContext context, ExpressionUse use)
    {
        if (use.IsValueUsed)
            return BindUnsupportedExpression(syntax);

        var operand = BindExpression(syntax.Expression, context, ExpressionUse.Expecting(_core.Exception));
        if (operand.Type == TypeSymbol.Null)
        {
            ReportNotThrowable();
            return new BoundThrowExpression(syntax, new BoundErrorExpression(syntax.Expression));
        }

        return new BoundThrowExpression(syntax, BindConversion(operand, _core.Exception, ReportNotThrowable));

        void ReportNotThrowable()
        {
            var (actual, needed) = TypeNames.Of(operand.Type, _core.Exception);
            var count = _diagnostics.Count;
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.OnlyExceptionsCanBeThrown, syntax.Expression.Span, NotesOnMismatch(operand, actual, _core.Exception), actual, needed);
            MarkCausedByNull(count, operand, _core.Exception);
        }
    }
}
