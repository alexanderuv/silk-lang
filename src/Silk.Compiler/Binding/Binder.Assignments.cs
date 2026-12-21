using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Assignments, compound assignments, and <c>++</c> and <c>--</c>: what can be assigned, and the
/// order in which a member and the value for it are evaluated (rule 6.9.5).
/// </summary>
internal sealed partial class Binder
{
    private BoundStatement BindAssignmentStatement(AssignmentStatement syntax, BindingContext context)
    {
        var assignment = AssignmentOperatorTable.ByKind[syntax.Kind];
        var target = BindAssignmentTarget(syntax.Target, context, isRead: assignment.Compound is not null);
        if (target is null)
        {
            // The value is bound only for its own errors.
            BindExpression(syntax.Value, context);
            return new BoundExpressionStatement(syntax, new BoundErrorExpression(syntax));
        }

        // `x op= e` means `x = x op e`, so only a plain assignment converts e to x's type.
        if (assignment.Compound is not { } compound)
        {
            var assigned = BindExpression(syntax.Value, context, ExpressionUse.Expecting(target.Type));
            return Assign(syntax, target, BindConversion(assigned, target.Type));
        }

        List<BoundStatement> statements = [];
        target = EvaluateOnce(syntax, target, statements);
        var value = BindBinaryOperator(syntax, compound, SpanOf(syntax.OperatorTokens), assignment.Spelling,
            Read(syntax.Target, target), BindExpression(syntax.Value, context));
        statements.Add(Assign(syntax, target, BindConversion(value, target.Type)));
        return statements is [var only] ? only : new BoundBlockStatement(syntax, statements);
    }

    /// <summary>
    /// Binds <c>++</c> or <c>--</c>. On a member it reads the member, applies the operator and
    /// assigns the result, and its value is held in a local, so the member is not read again.
    /// </summary>
    private BoundExpression BindIncrementExpression(UnaryExpression syntax, BindingContext context, ExpressionUse use)
    {
        var target = BindAssignmentTarget(syntax.Operand, context, isRead: true);
        if (target is null || target.Type == TypeSymbol.Error)
            return new BoundErrorExpression(syntax);

        var op = OperatorTable.LookupUnary(syntax.Kind, target.Type);
        if (op is null)
        {
            if (UnsupportedUnaryOperator(syntax.Kind, target.Type) is { } unsupported)
            {
                ReportUnsupported(SpanOf(syntax.OperatorTokens), unsupported);
                return new BoundErrorExpression(syntax);
            }

            _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedUnaryOperator, SpanOf(syntax.OperatorTokens),
                UnaryOperatorTable.ByKind[syntax.Kind].Spelling, target.Type.Name);
            return new BoundErrorExpression(syntax);
        }

        if (target is VariableTarget { Variable: var variable })
            return new BoundIncrementExpression(syntax, variable, op);

        List<BoundStatement> statements = [];
        target = EvaluateOnce(syntax, target, statements);
        var read = Read(syntax, target);
        if (!use.IsValueUsed)
        {
            statements.Add(Assign(syntax, target, new BoundUnaryExpression(syntax, op, read)));
            return new BoundBlockExpression(syntax, statements, value: null);
        }

        // The value is the one read for the postfix forms, and the one assigned for the prefix ones.
        var isPrefix = syntax.Kind is UnaryOperatorKind.PrefixIncrement or UnaryOperatorKind.PrefixDecrement;
        var value = new VariableSymbol("<value>", target.Type);
        statements.Add(new BoundVariableDeclaration(syntax, value, isPrefix ? new BoundUnaryExpression(syntax, op, read) : read));
        BoundExpression assigned = new BoundVariableExpression(syntax, value);
        statements.Add(Assign(syntax, target, isPrefix ? assigned : new BoundUnaryExpression(syntax, op, assigned)));
        return new BoundBlockExpression(syntax, statements, new BoundVariableExpression(syntax, value));
    }

    /// <summary>
    /// Binds the target of an assignment, or of <c>++</c> or <c>--</c>: a <c>var</c> local, a
    /// <c>let</c> declared without an initializer, or a property or field of a .NET type.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <param name="context">The context of the assignment.</param>
    /// <param name="isRead">
    /// Whether the target is read too, which a <c>let</c> cannot be before its assignment. Flow
    /// analysis checks that a <c>let</c> is assigned only once.
    /// </param>
    /// <returns>The target, or <see langword="null"/> after reporting why it cannot be assigned.</returns>
    private AssignmentTarget? BindAssignmentTarget(Expression target, BindingContext context, bool isRead)
    {
        switch (target)
        {
            case IdentifierExpression identifier:
                return BindVariableTarget(identifier, context, isRead);
            case MemberAccessExpression member:
                switch (ResolveMember(member, memberName: null, context))
                {
                    case null:
                        return null;
                    case ValueMemberMeaning { Member: var assigned, Receiver: var receiver }:
                        return CheckCanAssign(member, assigned, receiver, isRead) ? new MemberTarget(assigned, receiver) : null;
                    case (NamedType or NamespaceMeaning) and var meaning:
                        ReportNotAValue(meaning, target);
                        return null;
                }

                break;
            case IndexExpression or SelfExpression:
                BindUnsupportedExpression(target);
                return null;
        }

        _diagnostics.Report(DiagnosticDescriptors.Binder.InvalidAssignmentTarget, target.Span);
        return null;
    }

    private VariableTarget? BindVariableTarget(IdentifierExpression identifier, BindingContext context, bool isRead)
    {
        switch (context.Scope.LookupValue(identifier.Name))
        {
            case VariableSymbol { IsMutable: true } variable:
                return new VariableTarget(variable);
            case VariableSymbol { IsLoopVariable: true } variable:
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToLoopVariable, identifier.Span, variable.Name);
                return null;
            case VariableSymbol { HasInitializer: false } variable when !isRead:
                return new VariableTarget(variable);
            case VariableSymbol variable:
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToLet, identifier.Span, variable.Name);
                return null;
            case ParameterSymbol parameter:
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToParameter, identifier.Span, parameter.Name);
                return null;
            case null when FindTypeOrNamespace(identifier.Name) is { } meaning:
                ReportNotAValue(meaning, identifier);
                return null;
            case null:
                _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedIdentifier, identifier.Span, identifier.Name);
                return null;
            default:
                _diagnostics.Report(DiagnosticDescriptors.Binder.InvalidAssignmentTarget, identifier.Span);
                return null;
        }
    }

    /// <summary>
    /// Checks that <paramref name="member"/> of <paramref name="receiver"/> can be assigned, and
    /// read too if <paramref name="isRead"/>, or reports why not (rules 6.9.2 and 4.4).
    /// </summary>
    private bool CheckCanAssign(MemberAccessExpression syntax, MetadataValueMember member, BoundExpression? receiver, bool isRead)
    {
        var name = syntax.MemberName.Span;
        if (FindReasonNotToAssign(member) is { } reason)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToMember, name, member.DeclaringType.SilkName, member.Name, reason);
            return false;
        }

        if (isRead && !CheckCanRead(syntax, member))
            return false;

        if (isRead && member.MayBeNull)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberMayBeNull, name, member.DeclaringType.SilkName, member.Name);
            return false;
        }

        // A setter that does not change its struct can be used on any (rule 4.4).
        var setter = (member as MetadataProperty)?.Setter?.Method;
        if (receiver is { Type.IsValueType: true } && setter is not { IsReadOnly: true })
        {
            if (FindReasonNotToChange(receiver) is { } whyFixed)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotChangeMember, name, member.Name, whyFixed);
                return false;
            }

            // The changed copy would have to be stored back (rule 4.4.2).
            if (IsReadThroughProperty(receiver))
            {
                ReportUnsupported(syntax.Span, "Changing a struct through a .NET property");
                return false;
            }
        }

        var getter = isRead ? (member as MetadataProperty)?.Getter?.Method : null;
        ReportUsageNotices(member.UsageNotices.Union(getter?.UsageNotices ?? []).Union(setter?.UsageNotices ?? []), name, member.Name);
        return true;
    }

    /// <summary>
    /// Gets why no program can assign <paramref name="member"/>, or <see langword="null"/> if one can.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <param name="isNamed">Whether the reason names the member, because the error is about another one.</param>
    private static string? FindReasonNotToAssign(MetadataValueMember member, bool isNamed = false)
    {
        var subject = isNamed ? $"'{member.Name}'" : "it";
        return member switch
        {
            MetadataProperty { Setter: null } => $"{subject} has no setter",
            MetadataProperty { Setter: { Method: null, Visibility: var visibility } }
                => isNamed ? $"the setter of {subject} is {visibility}" : $"its setter is {visibility}",
            MetadataProperty { Setter.Method.IsInitOnly: true } => $"{subject} can only be set while the object is created",
            MetadataField { IsConstant: true } => $"{subject} is a constant",
            MetadataField { IsReadOnly: true } => $"{subject} is a read-only field",
            _ => null,
        };
    }

    /// <summary>
    /// Gets whether <paramref name="value"/>, a struct, is one that a .NET property returned, or
    /// is a field of one. A change to that copy would be lost unless it is stored back.
    /// </summary>
    private static bool IsReadThroughProperty(BoundExpression value) => value switch
    {
        BoundCallExpression { Property: not null } => true,
        BoundFieldExpression { Receiver: { Type.IsValueType: true } receiver } => IsReadThroughProperty(receiver),
        _ => false,
    };

    /// <summary>
    /// Gets why the members of <paramref name="value"/>, a struct, cannot be assigned, or
    /// <see langword="null"/> if it is in a place where it may change (rule 4.4), or is a copy
    /// that could be stored back through a property (rule 4.4.2).
    /// </summary>
    private static string? FindReasonNotToChange(BoundExpression value) => value switch
    {
        BoundVariableExpression { Variable: { IsLoopVariable: true, Name: var name } } => $"'{name}' is a loop variable; copy it into a 'var' first",
        BoundVariableExpression { Variable: { IsMutable: false, Name: var name } } => $"'{name}' is declared with 'let'; declare it with 'var' to allow changes",
        BoundVariableExpression => null,
        BoundParameterExpression { Parameter.Name: var name } => $"'{name}' is a parameter; copy it into a 'var' first",
        BoundFieldExpression { Field: var field, Receiver: var receiver } => FindReasonNotToAssign(field, isNamed: true) ?? FindReasonNotToChangeOwner(receiver),
        BoundCallExpression { Property: { } property, Receiver: var receiver }
            => FindReasonNotToAssign(property, isNamed: true) ?? (property.Setter?.Method is { IsReadOnly: true } ? null : FindReasonNotToChangeOwner(receiver)),
        BoundCallExpression => "it belongs to a copy returned by a call",
        _ => "it belongs to a copy",
    };

    /// <summary>
    /// Gets why the members of <paramref name="receiver"/> cannot be assigned if it is a struct.
    /// Those of an object or a type always can as far as it is concerned.
    /// </summary>
    private static string? FindReasonNotToChangeOwner(BoundExpression? receiver)
        => receiver is { Type.IsValueType: true } ? FindReasonNotToChange(receiver) : null;

    /// <summary>
    /// Returns <paramref name="target"/> as one that can be read and then assigned: what the
    /// member belongs to is evaluated by a declaration that is added to <paramref name="statements"/>.
    /// </summary>
    private static AssignmentTarget EvaluateOnce(SyntaxNode syntax, AssignmentTarget target, List<BoundStatement> statements)
        => target is MemberTarget { Receiver: { } receiver } member
            ? member with { Receiver = Places.StoreObject(syntax, receiver, statements) }
            : target;

    /// <summary>
    /// Reads <paramref name="target"/>, a result of <see cref="EvaluateOnce"/>.
    /// </summary>
    private static BoundExpression Read(SyntaxNode syntax, AssignmentTarget target) => target switch
    {
        VariableTarget { Variable: var variable } => new BoundVariableExpression(syntax, variable),
        MemberTarget { Member: var member, Receiver: var receiver } => ReadMember(syntax, member, receiver is null ? null : Places.Copy(receiver)),
        _ => throw new UnreachableException($"Unexpected target '{target}'."),
    };

    /// <summary>
    /// Assigns <paramref name="value"/>, already of the target's type, to <paramref name="target"/>.
    /// </summary>
    private static BoundStatement Assign(SyntaxNode syntax, AssignmentTarget target, BoundExpression value) => target switch
    {
        VariableTarget { Variable: var variable } => new BoundAssignmentStatement(syntax, variable, value),
        MemberTarget { Member: MetadataField field, Receiver: var receiver } => new BoundFieldAssignmentStatement(syntax, field, receiver, value),
        MemberTarget { Member: MetadataProperty { Setter.Method: { } setter }, Receiver: var receiver }
            => new BoundExpressionStatement(syntax, new BoundCallExpression(syntax, setter, [value], receiver: receiver)),
        _ => throw new UnreachableException($"Unexpected target '{target}'."),
    };

    /// <summary>
    /// The span covering a multi-token operator such as <c>+=</c> or <c>++</c>.
    /// </summary>
    private static TextSpan SpanOf(System.Collections.Immutable.ImmutableArray<Lexer.Token> tokens)
        => TextSpan.FromBounds(tokens[0].Span.Start, tokens[^1].Span.End);

    /// <summary>
    /// What an assignment stores a value in.
    /// </summary>
    /// <param name="Type">The type of the values it holds.</param>
    private abstract record AssignmentTarget(TypeSymbol Type);

    /// <summary>A local.</summary>
    /// <param name="Variable">The local.</param>
    private sealed record VariableTarget(VariableSymbol Variable) : AssignmentTarget(Variable.Type);

    /// <summary>A property or field that can be assigned.</summary>
    /// <param name="Member">The member.</param>
    /// <param name="Receiver">The value whose member it is, or <see langword="null"/> for a static one.</param>
    private sealed record MemberTarget(MetadataValueMember Member, BoundExpression? Receiver) : AssignmentTarget(Member.Type);
}
