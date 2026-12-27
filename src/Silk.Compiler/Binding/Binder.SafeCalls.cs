using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Safe calls <c>a?.b</c> (rules 7.4 and 7.5), which use a member of a value that may be null as <c>.</c> does one of a value
/// that is not.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds the value before the <c>?.</c> of <paramref name="syntax"/>, or reports that there is none, or that the safe call
    /// is not yet supported.
    /// </summary>
    /// <returns>The value, whose type is nullable, or <see langword="null"/> after an error.</returns>
    private ValueMeaning? ResolveSafeTarget(MemberAccessExpression syntax, BindingContext context)
    {
        var count = _diagnostics.Count;
        var value = BindExpression(syntax.Target, context);
        if (value.Type == TypeSymbol.Error)
        {
            ReportNameBeforeSafeCall(syntax, count);
            return null;
        }

        if (!CheckHasOwnType(value))
            return null;

        var unsupported = value switch
        {
            BoundSafeCallExpression => "A chain of safe calls",
            { Type: not NullableTypeSymbol } => "'?.' on a value whose type is not nullable",
            _ => null,
        };
        if (unsupported is null)
            return new ValueMeaning(value);

        ReportUnsupported(syntax.OperatorToken.Span, unsupported);
        return null;
    }

    /// <summary>
    /// Replaces the error, after the first <paramref name="count"/> diagnostics, that the name before the <c>?.</c> of
    /// <paramref name="syntax"/> is that of a type or namespace with one that says what <c>?.</c> needs (rule 5.5.8).
    /// </summary>
    private void ReportNameBeforeSafeCall(MemberAccessExpression syntax, int count)
    {
        var name = syntax.Target is IdentifierExpression identifier ? identifier.Identifier.Span : syntax.Target.Span;
        if (_diagnostics.Skip(count).FirstOrDefault(diagnostic => diagnostic.Span == name) is not { Descriptor: var descriptor })
            return;

        var kind = descriptor == DiagnosticDescriptors.Binder.TypeUsedAsValue ? "type"
            : descriptor == DiagnosticDescriptors.Binder.NamespaceUsedAsValue ? "namespace"
            : null;
        if (kind is null)
            return;

        _diagnostics.Truncate(count);
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.SafeCallNeedsValue, syntax.OperatorToken.Span, "?.", WrittenName(syntax.Target), kind);
    }

    /// <summary>
    /// Binds a safe call that reads a property or field.
    /// </summary>
    private BoundExpression BindSafeRead(MemberAccessExpression syntax, BindingContext context, ExpressionUse use)
    {
        if (ResolveSafeTarget(syntax, context) is not { Value: var receiver })
            return new BoundErrorExpression(syntax);

        var present = PresentValueOf(receiver, syntax);
        return ResolveMemberOfType(syntax, NamedTypeOf(present.Type), present, context) is { } member
            ? MakeSafe(syntax, receiver, present, ReadMemberAfterDot(syntax, member, context, use), use)
            : new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Binds a safe call of the method that <paramref name="callee"/> names, of <paramref name="receiver"/>.
    /// </summary>
    private BoundExpression BindSafeMethodCall(
        CallExpression syntax, MemberAccessExpression callee, BoundExpression receiver, BindingContext context, ExpressionUse use)
    {
        _conditionals[callee] = receiver;
        var present = PresentValueOf(receiver, callee);
        var call = BindMethodCall(syntax, callee, NamedTypeOf(present.Type), present, context);
        return MakeSafe(syntax, receiver, present, CheckNotNull(call, use), use);
    }

    /// <summary>
    /// Creates what the member of a safe call is used on: a local for the value of <paramref name="receiver"/> without its <c>?</c>.
    /// </summary>
    private static BoundVariableExpression PresentValueOf(BoundExpression receiver, MemberAccessExpression syntax)
        => new(syntax.Target, new VariableSymbol("<receiver>", receiver.Type.NonNullable, isMutable: true) { IsCopyOfNullable = true });

    /// <summary>
    /// Makes <paramref name="access"/>, which uses a member of <paramref name="present"/>, a safe call on
    /// <paramref name="receiver"/>. One without a value is not yet supported.
    /// </summary>
    private BoundExpression MakeSafe(
        Expression syntax, BoundExpression receiver, BoundVariableExpression present, BoundExpression access, ExpressionUse use)
    {
        if (access.Type == TypeSymbol.Error)
            return access;
        if (access.Type.HasValue && !use.IsDiscardedInTheEnd)
            return new BoundSafeCallExpression(syntax, receiver, present.Variable, access);

        ReportUnsupported(syntax.Span, use.IsDiscardedInTheEnd ? "A safe call as a statement" : "A safe call of a member without a value");
        return new BoundErrorExpression(syntax);
    }
}
