using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;

namespace Silk.Compiler.Binding;

/// <summary>
/// Safe calls <c>a?.b</c> and <c>a?[i]</c>, which use a member or an element of a value that may be null as
/// <c>.</c> and <c>[</c> do one of a value that is not. They can also be assigned.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds <paramref name="target"/>, the value before <paramref name="operator"/>, a <c>?.</c> or <c>?[</c>, or reports that
    /// there is none. The member after a <c>?.</c> is <paramref name="memberName"/>, a method if it <paramref name="isCall"/>. Those
    /// after a <c>?[</c> are <paramref name="arguments"/>.
    /// </summary>
    /// <returns>
    /// The value, or <see langword="null"/> after an error. If it is <see cref="IsCertainlyNotNull">certainly there</see>, the member
    /// is used as after a <c>.</c>.
    /// </returns>
    private ValueMeaning? ResolveSafeTarget(
        Expression target, Token @operator, BindingContext context, string? memberName = null, bool isCall = false, SeparatedList<Argument>? arguments = null)
    {
        var count = _diagnostics.Count;
        var value = BindExpression(target, context);
        if (value.Type == TypeSymbol.Error)
        {
            if (arguments is { } known)
                BindArgumentsOfUnknown(count, known, context);
            ReportNameBeforeSafeCall(target, @operator, count);
            RecordReceiver(target, PathEndKind.Unknown, context);
            return null;
        }

        if (!CheckHasOwnType(value))
            return null;

        CheckNullOperator(value.Type, SafeOperatorText(@operator), @operator.Span);
        if (value.Type is not NullableTypeSymbol)
            RecordReceiver(target, PathEndKind.Leaves, context);
        if (memberName is not null)
            value = WithMember(value, memberName, context.Scope, isCall);
        return new ValueMeaning(value);
    }

    /// <summary>
    /// Replaces the error, after the first <paramref name="count"/> diagnostics, that the name <paramref name="target"/>
    /// before <paramref name="operator"/> is that of a type or namespace with one that says what the operator needs.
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

        var present = PresentOf(receiver, syntax.Target);
        return ResolveMemberOfValue(syntax, TypeOfMembers(new ValueMeaning(present)), present, present, context) is { } member
            ? MakeSafe(syntax, receiver, present, ReadMemberAfterDot(syntax, member, context))
            : new BoundErrorExpression(syntax);
    }

    /// <summary>
    /// Binds a safe subscript <c>a?[i]</c> used as a value.
    /// </summary>
    private BoundExpression BindSafeSubscript(IndexExpression syntax, BindingContext context)
    {
        if (ResolveSafeTarget(syntax.Target, syntax.OpenBracket, context, arguments: syntax.Arguments) is not { Value: var receiver })
            return new BoundErrorExpression(syntax);

        var present = PresentOf(receiver, syntax.Target);
        var element = ReadSubscript(syntax, ResolveSubscriptOf(present, syntax, context), context);
        return MakeSafe(syntax, receiver, present, element);
    }

    /// <summary>
    /// Binds a safe call of the method that <paramref name="callee"/> names, of <paramref name="receiver"/>.
    /// </summary>
    private BoundExpression BindSafeMethodCall(CallExpression syntax, MemberAccessExpression callee, BoundExpression receiver, BindingContext context)
    {
        var present = PresentOf(receiver, callee.Target);
        var call = BindMethodCallOnValue(syntax, callee, TypeOfMembers(new ValueMeaning(present)), present, present, context);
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
    /// <param name="arguments">The arguments after a <c>?[</c>.</param>
    private AssignmentTarget? BindSafeTarget(
        Expression target, Token @operator, BindingContext context, string? memberName, Func<BoundExpression, AssignmentTarget?> bindAccess, SeparatedList<Argument>? arguments = null)
    {
        if (ResolveSafeTarget(target, @operator, context, memberName, arguments: arguments) is not { Value: var receiver })
            return null;

        var present = PresentOf(receiver, target);
        var access = bindAccess(present);
        return access is not null && FindCopy(present) is { } variable ? new SafeTarget(access, receiver, variable) : access;
    }

    /// <summary>
    /// Gets what the member of a safe call is used on: the local for the value of <paramref name="receiver"/>, which
    /// <paramref name="target"/> is bound to, or the receiver itself if it is certainly there (see <see cref="ResolveSafeTarget"/>).
    /// </summary>
    private BoundExpression PresentOf(BoundExpression receiver, Expression target)
    {
        if (IsCertainlyNotNull(receiver))
            return receiver;

        var present = PresentValueOf(receiver, target);
        _body.RecordNullableReceiver(present.Variable, receiver);
        return WithTypesOf(receiver, present);
    }

    /// <summary>
    /// Finds the local that <paramref name="present"/>, a result of <see cref="PresentOf"/>, reads, or returns <see langword="null"/> if it is the receiver.
    /// </summary>
    private static VariableSymbol? FindCopy(BoundExpression present)
        => WithoutSmartCast(present) is BoundVariableExpression { Variable: { IsCopyOfNullable: true } variable } ? variable : null;

    /// <summary>
    /// Creates what the member of a safe call is used on, or what a <c>??</c> gives if its left operand is not null: a local for
    /// the value of <paramref name="receiver"/>, which <paramref name="target"/> is bound to, without its <c>?</c>.
    /// </summary>
    private static BoundVariableExpression PresentValueOf(BoundExpression receiver, Expression target)
        => new(target, new VariableSymbol("<receiver>", receiver.Type.NonNullable, isMutable: true) { IsCopyOfNullable = true });

    /// <summary>
    /// Gets the receiver of <paramref name="syntax"/>, if it is a safe call or an assignment to one, and what is evaluated only if
    /// that is not null: the arguments, and then the value to assign.
    /// </summary>
    private static (Expression Target, IEnumerable<SyntaxNode> Skippable)? PartsOfSafeCall(SyntaxNode syntax) => syntax switch
    {
        CallExpression { Callee: MemberAccessExpression { IsSafeNavigation: true, Target: var target }, Arguments: var arguments } => (target, arguments),
        IndexExpression { IsSafeNavigation: true, Target: var target, Arguments: var arguments } => (target, arguments),
        MemberAccessExpression { IsSafeNavigation: true, Target: var target } => (target, []),
        AssignmentStatement { Target: MemberAccessExpression { IsSafeNavigation: true, Target: var target }, Value: var value } => (target, [value]),
        AssignmentStatement { Target: IndexExpression { IsSafeNavigation: true, Target: var target, Arguments: var arguments }, Value: var value } => (target, [.. arguments, value]),
        _ => null,
    };

    /// <summary>
    /// Makes <paramref name="access"/>, which uses a member or element of <paramref name="present"/>, a safe call on
    /// <paramref name="receiver"/>, unless it is an error. If both are the same value, nothing is tested, but the type is that of
    /// a safe call all the same, so the code after one that never returns counts as reachable.
    /// </summary>
    private static BoundExpression MakeSafe(Expression syntax, BoundExpression receiver, BoundExpression present, BoundExpression access)
        => access.Type == TypeSymbol.Error ? access
            : FindCopy(present) is { } variable ? new BoundSafeCallExpression(syntax, receiver, variable, access)
            : access.Type.HasValue && access.Type is not NullableTypeSymbol ? new BoundConversionExpression(access, MadeNullable(access.Type), syntax)
            : access.Type == TypeSymbol.Nothing ? new BoundIfExpression(syntax, new BoundLiteralExpression(syntax, ConstantValue.Create(true)), access, @else: null, TypeSymbol.Unit)
            : access;

    /// <summary>
    /// Finds the use of the member or element that <see cref="MakeSafe"/> only converted to a nullable type to give
    /// <paramref name="value"/>, or returns <see langword="null"/> if it is anything else.
    /// </summary>
    private static BoundExpression? FindConvertedAccess(BoundExpression value)
        => value is BoundConversionExpression { Syntax: { } syntax, Operand: var access, Type: var type }
            && access.Syntax == syntax && access.Type.NonNullable == type.NonNullable && PartsOfSafeCall(syntax) is not null ? access : null;
}
