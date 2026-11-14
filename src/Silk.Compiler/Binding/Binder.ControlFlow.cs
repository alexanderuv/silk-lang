using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// Conditionals and loops.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds the condition of <c>if</c>, <c>while</c>, <c>do-while</c> or <c>when</c>,
    /// which must be a <c>Bool</c>: nothing converts to <c>Bool</c> implicitly.
    /// </summary>
    private BoundExpression BindCondition(Expression syntax, BindingContext context)
    {
        var condition = BindExpression(syntax, context);
        return BindConversion(condition, TypeSymbol.Bool, () =>
            _diagnostics.Report(DiagnosticDescriptors.Binder.ConditionMustBeBool, syntax.Span, condition.Type.Name));
    }

    /// <summary>
    /// Binds an <c>if</c> in statement position: <c>else</c> is optional and the
    /// branches' values, if any, are discarded.
    /// </summary>
    private BoundIfExpression BindIfStatement(IfExpression syntax, BindingContext context)
    {
        var condition = BindCondition(syntax.Condition, context);
        var then = BindStatementBranch(syntax.ThenBranch, context);
        BoundExpression? @else = syntax.ElseBranch switch
        {
            IfExpression elseIf => BindIfStatement(elseIf, context),
            Block block => BindStatementBranch(block, context),
            _ => null,
        };

        return new BoundIfExpression(syntax, condition, then, @else, TypeSymbol.Unit);
    }

    /// <summary>
    /// Binds an <c>if</c> whose value is used. Its type is the unification of its
    /// branches (<see cref="UnifyBranches"/>). Without <c>else</c> it has no value, which
    /// is only allowed when the then branch has none either.
    /// </summary>
    private BoundExpression BindIfExpression(IfExpression syntax, BindingContext context)
    {
        var condition = BindCondition(syntax.Condition, context);
        var then = BindValueBranch(syntax.ThenBranch, context);

        if (syntax.ElseBranch is null)
        {
            if (then.Type.HasValue)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.IfExpressionMissingElse, syntax.IfKeyword.Span);
                return new BoundErrorExpression(syntax);
            }

            return new BoundIfExpression(syntax, condition, then, null, TypeSymbol.Unit);
        }

        var @else = BindValueBranch(syntax.ElseBranch, context);
        var (type, branches) = UnifyBranches(syntax.IfKeyword.Span, "if", [then, @else]);
        return type == TypeSymbol.Error
            ? new BoundErrorExpression(syntax)
            : new BoundIfExpression(syntax, condition, branches[0], branches[1], type);
    }

    /// <summary>
    /// Binds a ternary <c>condition ? whenTrue : whenFalse</c> as a conditional with
    /// both branches. Its type is the unification of its branches, as for an
    /// <c>if</c> expression, and only the selected branch is evaluated.
    /// </summary>
    private BoundExpression BindTernary(TernaryExpression syntax, BindingContext context)
    {
        var condition = BindCondition(syntax.Condition, context);
        var whenTrue = BindValueBranch(syntax.WhenTrue, context);
        var whenFalse = BindValueBranch(syntax.WhenFalse, context);
        var (type, branches) = UnifyBranches(syntax.QuestionToken.Span, "? :", [whenTrue, whenFalse]);
        return type == TypeSymbol.Error
            ? new BoundErrorExpression(syntax)
            : new BoundIfExpression(syntax, condition, branches[0], branches[1], type);
    }

    /// <summary>
    /// Binds a branch whose value is used: a block, whose value is its trailing
    /// expression, an expression (the nested <c>if</c> of an <c>else if</c>, or a
    /// <c>when</c> body), or a statement such as an assignment, which has no value.
    /// </summary>
    private BoundExpression BindValueBranch(SyntaxNode syntax, BindingContext context) => syntax switch
    {
        Block block => BindValueBlock(block, context.WithBlockScope()),
        Expression expression and not (WhileStatement or DoWhileStatement or ForStatement) => BindExpression(expression, context),
        _ => BindStatementBranch(syntax, context),
    };

    /// <summary>
    /// Binds a block in the scope of <paramref name="context"/>. If it ends in an
    /// expression (not an assignment or a loop) that expression is the block's value;
    /// otherwise the block has no value.
    /// </summary>
    private BoundBlockExpression BindValueBlock(Block block, BindingContext context)
    {
        var syntaxStatements = block.Statements;
        var valueSyntax = syntaxStatements is [.., ExpressionStatement
        {
            Expression: not (AssignmentExpression or WhileStatement or DoWhileStatement or ForStatement) and var trailing
        }] ? trailing : null;

        var count = valueSyntax is null ? syntaxStatements.Length : syntaxStatements.Length - 1;
        var statements = syntaxStatements.Take(count).Select(statement => BindStatement(statement, context)).ToList();
        var value = valueSyntax is null ? null : BindExpression(valueSyntax, context);
        return new BoundBlockExpression(block, statements, value);
    }

    /// <summary>
    /// Finds the type of a conditional expression from the types of its branches and
    /// converts each branch to it. Branches of type <c>Nothing</c> (such as a
    /// <c>return</c>) fit any type. The type is the branch type every other value
    /// converts to implicitly (unsuffixed literals adapt), so only the exact
    /// widenings apply: <c>Int</c> and <c>Long</c> give <c>Long</c>, but <c>Int</c> and
    /// <c>String</c> are an error. Branches without a value give <c>Unit</c>, and
    /// mixing them with values is an error.
    /// </summary>
    /// <param name="keywordSpan">The construct's keyword, where incompatible types are reported.</param>
    /// <param name="construct">The construct's keyword, for diagnostics.</param>
    /// <param name="branches">The bound branches, in order.</param>
    private (TypeSymbol Type, IReadOnlyList<BoundExpression> Branches) UnifyBranches(
        Text.TextSpan keywordSpan, string construct, IReadOnlyList<BoundExpression> branches)
    {
        if (branches.Any(b => b.Type == TypeSymbol.Error))
            return (TypeSymbol.Error, branches);

        var values = branches.Where(b => b.Type.HasValue).ToList();
        var units = branches.Where(b => b.Type == TypeSymbol.Unit).ToList();

        if (values.Count == 0)
            return (units.Count > 0 ? TypeSymbol.Unit : TypeSymbol.Nothing, branches);

        if (units.Count > 0)
        {
            foreach (var unit in units)
            {
                var span = unit is BoundBlockExpression { Value: { } value } ? value.Syntax!.Span : unit.Syntax!.Span;
                _diagnostics.Report(DiagnosticDescriptors.Binder.ExpressionHasNoValue, span, TypeSymbol.Unit.Name);
            }

            return (TypeSymbol.Error, branches);
        }

        // Prefer the type of a branch that isn't an adaptable literal.
        var candidates = values.OrderBy(v => IsAdaptableLiteral(v) ? 1 : 0).Select(v => v.Type).Distinct();
        var type = candidates.FirstOrDefault(t => values.All(v => CanConvert(v, t)));
        if (type is null)
        {
            var first = values[0].Type;
            var other = values.First(v => !CanConvert(v, first)).Type;
            _diagnostics.Report(DiagnosticDescriptors.Binder.IncompatibleBranchTypes, keywordSpan, construct, first.Name, other.Name);
            return (TypeSymbol.Error, branches);
        }

        return (type, branches.Select(b => BindConversion(b, type)).ToList());
    }

    private static bool IsAdaptableLiteral(BoundExpression expression)
        => expression is BoundLiteralExpression { AdaptsToTargetType: true }
            || expression is BoundBlockExpression { Value: { } value } && IsAdaptableLiteral(value);

    /// <summary>
    /// Binds a branch whose value is not used, in its own scope: a block, or a
    /// single statement or expression.
    /// </summary>
    private BoundBlockExpression BindStatementBranch(SyntaxNode syntax, BindingContext context) => syntax switch
    {
        Block block => new(block, BindStatements(block, context.WithBlockScope()), value: null),
        Expression expression and not (WhileStatement or DoWhileStatement or ForStatement) => new(expression,
            [new BoundExpressionStatement(expression, BindStatementExpression(expression, context.WithBlockScope()))], value: null),
        _ => new(syntax, [BindStatement(syntax, context.WithBlockScope())], value: null),
    };

    private BoundWhileStatement BindWhileStatement(WhileStatement syntax, BindingContext context)
    {
        var target = DeclareLoop(syntax.Label, context);
        var condition = BindCondition(syntax.Condition, context);
        var body = BindBlock(syntax.Body, context.InLoop(target));
        return new BoundWhileStatement(syntax, target, condition, body);
    }

    /// <summary>
    /// Creates the jump target of a loop, reporting a label already used by an
    /// enclosing loop.
    /// </summary>
    private LoopTarget DeclareLoop(Token? label, BindingContext context)
    {
        if (label is not { } labelToken)
            return new LoopTarget(null);

        var name = LabelName(labelToken);
        if (context.Loops.Any(loop => loop.Name == name))
            _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateLoopLabel, labelToken.Span, name);

        return new LoopTarget(name);
    }

    private static string LabelName(Token label) => label.Value as string ?? "";

    /// <summary>
    /// Gets <paramref name="expression"/> without the parentheses around it.
    /// </summary>
    private static Expression WithoutParentheses(Expression expression)
    {
        while (expression is ParenthesizedExpression parenthesized)
            expression = parenthesized.Expression;
        return expression;
    }

    private BoundExpression BindBreakExpression(BreakExpression syntax, BindingContext context)
    {
        var target = ResolveJump(syntax, "break", syntax.Label, context);
        return target is null ? new BoundErrorExpression(syntax) : new BoundBreakExpression(syntax, target);
    }

    private BoundExpression BindContinueExpression(ContinueExpression syntax, BindingContext context)
    {
        var target = ResolveJump(syntax, "continue", syntax.Label, context);
        return target is null ? new BoundErrorExpression(syntax) : new BoundContinueExpression(syntax, target);
    }

    /// <summary>
    /// Finds the loop a jump targets: the innermost enclosing loop, or the enclosing
    /// loop with the jump's label (rules 6.17–6.20).
    /// </summary>
    private LoopTarget? ResolveJump(Expression syntax, string keyword, Token? label, BindingContext context)
    {
        if (context.Loops.IsEmpty)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.JumpOutsideLoop, syntax.Span, keyword);
            return null;
        }

        if (label is not { } labelToken)
            return context.Loops.Peek();

        var name = LabelName(labelToken);
        var target = context.Loops.FirstOrDefault(loop => loop.Name == name);
        if (target is null)
            _diagnostics.Report(DiagnosticDescriptors.Binder.UnknownLoopLabel, labelToken.Span, name);
        return target;
    }

    /// <summary>
    /// Binds a <c>for</c> loop. Only ranges can be iterated so far.
    /// </summary>
    private BoundStatement BindForStatement(ForStatement syntax, BindingContext context)
    {
        if (syntax.Destructuring is not null)
        {
            ReportUnsupported(syntax.Destructuring.Span, "Destructuring in a 'for' loop");
            return new BoundExpressionStatement(syntax, new BoundErrorExpression(syntax));
        }

        var name = syntax.Variable.Value as string ?? "";
        if (syntax.BindingKeyword is { } keyword)
            _diagnostics.Report(DiagnosticDescriptors.Binder.LoopVariableKeyword, keyword.Span, keyword.Kind == TokenKind.VarKeyword ? "var" : "let");

        if (WithoutParentheses(syntax.Iterable) is not RangeExpression range)
        {
            ReportUnsupported(syntax.Iterable.Span, "A 'for' loop over anything but a range");
            return new BoundExpressionStatement(syntax, new BoundErrorExpression(syntax));
        }

        var (lower, upper, elementType) = BindRangeBounds(range, syntax.VariableType, context);

        // The loop variable is scoped to the loop, outside the body's own scope, so
        // the body may shadow it.
        var target = DeclareLoop(syntax.Label, context);
        var variable = new VariableSymbol(name, elementType, isMutable: false, isLoopVariable: true);
        var loopContext = context.WithBlockScope().InLoop(target);
        loopContext.Scope.TryDeclare(variable);
        var body = BindBlock(syntax.Body, loopContext);

        return new BoundForRangeStatement(syntax, target, variable, lower, upper, range.IsInclusive, body);
    }

    /// <summary>
    /// Binds the bounds of a range and finds its element type: the type of
    /// <paramref name="annotation"/> if given, otherwise the type of a bound the other
    /// converts to implicitly (an unsuffixed literal adapts to the other bound). The
    /// element type must be an integer.
    /// </summary>
    private (BoundExpression Lower, BoundExpression Upper, TypeSymbol ElementType) BindRangeBounds(
        RangeExpression range, Syntax.Nodes.Types.TypeSyntax? annotation, BindingContext context)
    {
        // The annotation is bound before the bounds, so its diagnostics come first.
        var annotatedType = annotation is null ? null : BindType(annotation);
        var lower = BindExpression(range.Start, context);
        var upper = BindExpression(range.End, context);

        if (annotation is not null && annotatedType is not null)
        {
            if (annotatedType != TypeSymbol.Error && !annotatedType.IsInteger)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.RangeBoundsMustBeIntegers, annotation.Span, annotatedType.Name);
                return (lower, upper, TypeSymbol.Error);
            }

            return (BindConversion(lower, annotatedType), BindConversion(upper, annotatedType), annotatedType);
        }

        var elementType = RangeElementType(range, lower, upper);
        return elementType == TypeSymbol.Error
            ? (lower, upper, TypeSymbol.Error)
            : (BindConversion(lower, elementType), BindConversion(upper, elementType), elementType);
    }

    /// <summary>
    /// Finds the element type of a range from its bound bounds: the type of a bound
    /// the other converts to implicitly, preferring a bound that is not an unsuffixed
    /// literal. Reports non-integer and incompatible bounds, and returns the error
    /// type for them.
    /// </summary>
    private TypeSymbol RangeElementType(RangeExpression range, BoundExpression lower, BoundExpression upper)
    {
        // One bad bound is enough to report.
        if (!CheckRangeBound(lower) || !CheckRangeBound(upper))
            return TypeSymbol.Error;

        if (CanConvert(upper, lower.Type) && !(IsAdaptableLiteral(lower) && !IsAdaptableLiteral(upper)))
            return lower.Type;
        if (CanConvert(lower, upper.Type))
            return upper.Type;

        _diagnostics.Report(DiagnosticDescriptors.Binder.IncompatibleRangeBounds, range.Span, lower.Type.Name, upper.Type.Name);
        return TypeSymbol.Error;
    }

    /// <summary>
    /// Reports a range bound that is not an integer. Error-typed bounds were already reported.
    /// </summary>
    private bool CheckRangeBound(BoundExpression bound)
    {
        if (bound.Type == TypeSymbol.Error)
            return false;
        if (!CheckHasValue(bound))
            return false;
        if (bound.Type.IsInteger)
            return true;

        _diagnostics.Report(DiagnosticDescriptors.Binder.RangeBoundsMustBeIntegers, bound.Syntax!.Span, bound.Type.Name);
        return false;
    }

    /// <summary>
    /// Ranges are not values yet: they only appear as the iterable of a <c>for</c>
    /// loop and in the <c>in</c> conditions of <c>when</c>.
    /// </summary>
    private BoundExpression BindRangeValue(RangeExpression syntax)
    {
        ReportUnsupported(syntax.Span, "A range used as a value");
        return new BoundErrorExpression(syntax);
    }

    private BoundDoWhileStatement BindDoWhileStatement(DoWhileStatement syntax, BindingContext context)
    {
        // The body's scope closes before the condition, as for every other block.
        var target = DeclareLoop(syntax.Label, context);
        var body = BindBlock(syntax.Body, context.InLoop(target));
        var condition = BindCondition(syntax.Condition, context);
        return new BoundDoWhileStatement(syntax, target, body, condition);
    }
}
