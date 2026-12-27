using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// Safe calls <c>a?.b</c> and <c>a?[i]</c> (rules 7.4 and 7.5), which use a member or an element of a value that may be null as
/// <c>.</c> and <c>[</c> do one of a value that is not. They can also be assigned (rule 6.9.3.1).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds <paramref name="target"/>, the value before <paramref name="operator"/>, a <c>?.</c> or <c>?[</c>, or reports that
    /// there is none, or that the safe call is not yet supported. The member after a <c>?.</c> is <paramref name="memberName"/>.
    /// </summary>
    /// <returns>The value, whose type is nullable, or <see langword="null"/> after an error.</returns>
    private ValueMeaning? ResolveSafeTarget(Expression target, Token @operator, BindingContext context, string? memberName = null)
    {
        var count = _diagnostics.Count;
        var value = BindExpression(target, context);
        if (value.Type == TypeSymbol.Error)
        {
            ReportNameBeforeSafeCall(target, @operator, count);
            return null;
        }

        if (!CheckHasOwnType(value))
            return null;

        value = ForNullOperator(value, memberName, context.Scope);
        if (value.Type is NullableTypeSymbol)
            return new ValueMeaning(value);

        ReportUnsupported(@operator.Span, $"'{SafeOperatorText(@operator)}' on a value whose type is not nullable");
        return null;
    }

    /// <summary>
    /// Replaces the error, after the first <paramref name="count"/> diagnostics, that the name <paramref name="target"/>
    /// before <paramref name="operator"/> is that of a type or namespace with one that says what the operator needs (rule 5.5.8).
    /// </summary>
    private void ReportNameBeforeSafeCall(Expression target, Token @operator, int count)
    {
        var name = target is IdentifierExpression identifier ? identifier.Identifier.Span : target.Span;
        if (_diagnostics.Skip(count).FirstOrDefault(diagnostic => diagnostic.Span == name) is not { Descriptor: var descriptor })
            return;

        var kind = descriptor == DiagnosticDescriptors.Binder.TypeUsedAsValue ? "type"
            : descriptor == DiagnosticDescriptors.Binder.NamespaceUsedAsValue ? "namespace"
            : null;
        if (kind is null)
            return;

        _diagnostics.Truncate(count);
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.SafeCallNeedsValue, @operator.Span, SafeOperatorText(@operator), WrittenName(target), kind);
    }

    private static string SafeOperatorText(Token @operator) => @operator.Kind == TokenKind.QuestionDot ? "?." : "?[";

    /// <summary>
    /// Binds a safe call that reads a property or field.
    /// </summary>
    private BoundExpression BindSafeRead(MemberAccessExpression syntax, BindingContext context)
    {
        if (ResolveSafeTarget(syntax.Target, syntax.OperatorToken, context, syntax.Name) is not { Value: var receiver })
            return new BoundErrorExpression(syntax);

        var present = PresentValueOf(receiver, syntax.Target);
        return ResolveMemberOfType(syntax, NamedTypeOf(present.Type), present, context) is { } member
            ? MakeSafe(syntax, receiver, present, ReadMemberAfterDot(syntax, member, context))
            : new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Binds a safe subscript <c>a?[i]</c> used as a value.
    /// </summary>
    private BoundExpression BindSafeSubscript(IndexExpression syntax, BindingContext context)
    {
        if (ResolveSafeTarget(syntax.Target, syntax.OpenBracket, context) is not { Value: var receiver })
            return new BoundErrorExpression(syntax);

        _conditionals[syntax.Target] = receiver;
        var present = PresentValueOf(receiver, syntax.Target);
        var element = ReadSubscript(syntax, ResolveSubscriptOf(present, syntax, context), context);
        return MakeSafe(syntax, receiver, present, element);
    }

    /// <summary>
    /// Binds a safe call of the method that <paramref name="callee"/> names, of <paramref name="receiver"/>.
    /// </summary>
    private BoundExpression BindSafeMethodCall(CallExpression syntax, MemberAccessExpression callee, BoundExpression receiver, BindingContext context)
    {
        _conditionals[callee.Target] = receiver;
        var present = PresentValueOf(receiver, callee.Target);
        var call = BindMethodCall(syntax, callee, NamedTypeOf(present.Type), present, context);
        return MakeSafe(syntax, receiver, present, call);
    }

    /// <summary>
    /// Binds the target of an assignment that is a safe call of the value <paramref name="target"/>, before
    /// <paramref name="operator"/>.
    /// </summary>
    /// <param name="target">The value before the <c>?</c>.</param>
    /// <param name="operator">The <c>?.</c> or <c>?[</c>.</param>
    /// <param name="context">The context of the assignment.</param>
    /// <param name="memberName">The member after a <c>?.</c>, or <see langword="null"/> for an element.</param>
    /// <param name="bindAccess">Binds the member or element of the value that is not null, or reports why it cannot be assigned.</param>
    private SafeTarget? BindSafeTarget(
        Expression target, Token @operator, BindingContext context, string? memberName, Func<BoundVariableExpression, AssignmentTarget?> bindAccess)
    {
        if (ResolveSafeTarget(target, @operator, context, memberName) is not { Value: var receiver })
            return null;

        _conditionals[target] = receiver;
        var present = PresentValueOf(receiver, target);
        return bindAccess(present) is { } access ? new SafeTarget(access, receiver, present.Variable) : null;
    }

    /// <summary>
    /// Creates what the member of a safe call is used on, or what a <c>??</c> gives if its left operand is not null: a local for
    /// the value of <paramref name="receiver"/>, which <paramref name="target"/> is bound to, without its <c>?</c>.
    /// </summary>
    private static BoundVariableExpression PresentValueOf(BoundExpression receiver, Expression target)
        => new(target, new VariableSymbol("<receiver>", receiver.Type.NonNullable, isMutable: true) { IsCopyOfNullable = true });

    /// <summary>
    /// Gets the receiver of <paramref name="syntax"/>, if it is a safe call that has arguments or an assignment to a safe call,
    /// and what is evaluated only if that is not null: the arguments, and then the value to assign.
    /// </summary>
    internal static (Expression Target, IEnumerable<SyntaxNode> Skippable)? PartsOfSafeCall(SyntaxNode syntax) => syntax switch
    {
        CallExpression { Callee: MemberAccessExpression { IsSafeNavigation: true, Target: var target }, Arguments: var arguments } => (target, arguments),
        IndexExpression { IsSafeNavigation: true, Target: var target, Arguments: var arguments } => (target, arguments),
        AssignmentStatement { Target: MemberAccessExpression { IsSafeNavigation: true, Target: var target }, Value: var value } => (target, [value]),
        AssignmentStatement { Target: IndexExpression { IsSafeNavigation: true, Target: var target, Arguments: var arguments }, Value: var value } => (target, [.. arguments, value]),
        _ => null,
    };

    /// <summary>
    /// Makes <paramref name="access"/>, which uses a member or element of <paramref name="present"/>, a safe call on
    /// <paramref name="receiver"/>, unless it is an error.
    /// </summary>
    private static BoundExpression MakeSafe(
        Expression syntax, BoundExpression receiver, BoundVariableExpression present, BoundExpression access)
        => access.Type == TypeSymbol.Error ? access : new BoundSafeCallExpression(syntax, receiver, present.Variable, access);
}
