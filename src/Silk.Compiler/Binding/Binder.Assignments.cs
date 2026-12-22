using System.Collections.Immutable;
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
            ReportUnaryOperator(syntax.Kind, SpanOf(syntax.OperatorTokens), target.Type);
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
    /// <c>let</c> declared without an initializer, a property, field or indexer of a .NET type, or
    /// an element of an array.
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
                    case ValueMemberMeaning { Member: PropertySymbol }:
                        ReportUnsupported(member.MemberName.Span, "Assigning a property of a struct");
                        return null;
                    case ValueMemberMeaning { Member: MetadataValueMember assigned, Receiver: var receiver }:
                        return CheckCanAssign(member.MemberName.Span, member, assigned, receiver, isRead) ? new MemberTarget(assigned, receiver) : null;
                    case (NamedType or NamespaceMeaning) and var meaning:
                        ReportNotAValue(meaning, target);
                        return null;
                }

                break;
            case IndexExpression index:
                var bracket = index.OpenBracket.Span;
                switch (ResolveSubscript(index, context))
                {
                    case IndexerTarget { Property: var property, Receiver: var indexed } indexer:
                        return CheckCanAssign(bracket, index, property, indexed, isRead) ? indexer : null;
                    case ElementTarget { Array.Type: ArrayTypeSymbol { ElementNullability: ElementNullability.Nullable } array } when isRead:
                        _diagnostics.Report(DiagnosticDescriptors.Binder.MemberMayBeNull, bracket, array.Name, MetadataIndexer.SilkName);
                        return null;
                    case var element:
                        return element;
                }

            case SelfExpression self:
                if (BindSelfExpression(self, context).Type != TypeSymbol.Error)
                    ReportUnsupported(self.Span, "Assigning 'self'");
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
            case PropertySymbol:
                ReportUnsupported(identifier.Span, "Assigning a property of a struct");
                return null;
            case null or (FunctionSymbol and not MethodSymbol) when ReportNameOfNoMember(identifier.Name, identifier.Span, context):
                return null;
            case null when FindTypeOrNamespace(identifier.Name) is { } meaning:
                ReportNotAValue(meaning, identifier);
                return null;
            case null:
                ReportUndefinedName(DiagnosticDescriptors.Binder.UndefinedIdentifier, identifier.Span, identifier.Name);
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
    /// <param name="name">Where the member is named, or the bracket of an indexer, which has no name.</param>
    /// <param name="syntax">The use of the member.</param>
    /// <param name="member">The member.</param>
    /// <param name="receiver">The value whose member it is, or <see langword="null"/> for a static one.</param>
    /// <param name="isRead">Whether the member is read too.</param>
    private bool CheckCanAssign(TextSpan name, Expression syntax, MetadataValueMember member, BoundExpression? receiver, bool isRead)
    {
        if (FindReasonNotToAssign(member) is { } reason)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToMember, name, member.DeclaringType.SilkName, member.MemberName, reason);
            return false;
        }

        if (member is MetadataProperty { Setter.Method: { Obstacle: { } obstacle } blocked })
        {
            ReportObstacle(name, blocked.DeclaringType, member.MemberName, obstacle);
            return false;
        }

        if (isRead && !CheckCanRead(name, member))
            return false;

        if (isRead && member.MayBeNull)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MemberMayBeNull, name, member.DeclaringType.SilkName, member.MemberName);
            return false;
        }

        // A setter that does not change its struct can be used on any (rule 4.4).
        var setter = (member as MetadataProperty)?.Setter?.Method;
        if (receiver is { Type.IsValueType: true } && setter is not { IsReadOnly: true })
        {
            if (IsReadFromStruct(receiver))
            {
                ReportUnsupported(syntax.Span, "Changing a struct inside a struct");
                return false;
            }

            if (FindReasonNotToChange(receiver) is { } whyFixed)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotChangeMember, name, member.MemberName, whyFixed);
                return false;
            }

            // The changed copy would have to be stored back (rule 4.4.2).
            if (FindPropertyReadThrough(receiver) is { } property)
            {
                ReportUnsupported(syntax.Span, $"Changing a struct through a .NET {(property.IsIndexer ? "indexer" : "property")}");
                return false;
            }
        }

        ReportUsageNotices(member, name, isRead, isAssigned: true);
        return true;
    }

    /// <summary>
    /// Gets why no program can assign <paramref name="member"/>, or <see langword="null"/> if one can.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <param name="isNamed">Whether the reason names the member, because the error is about another one.</param>
    private static string? FindReasonNotToAssign(MetadataValueMember member, bool isNamed = false)
    {
        var subject = isNamed ? $"'{member.MemberName}'" : "it";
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
    /// Finds the .NET property or indexer that returned <paramref name="value"/>, a struct, or the
    /// one it is a field of. A change to that copy would be lost unless it is stored back.
    /// </summary>
    private static MetadataProperty? FindPropertyReadThrough(BoundExpression value) => value switch
    {
        BoundCallExpression { Property: { } property } => property,
        BoundFieldExpression { Receiver: { Type.IsValueType: true } receiver } => FindPropertyReadThrough(receiver),
        _ => null,
    };

    /// <summary>
    /// Gets why the members of <paramref name="value"/>, a struct, cannot be assigned, or
    /// <see langword="null"/> if it is in a place where it may change (rule 4.4), or is a copy
    /// that could be stored back through a property or an indexer (rule 4.4.2).
    /// </summary>
    private static string? FindReasonNotToChange(BoundExpression value) => value switch
    {
        BoundVariableExpression { Variable: { IsLoopVariable: true, Name: var name } } => $"'{name}' is a loop variable; copy it into a 'var' first",
        BoundVariableExpression { Variable: { IsMutable: false, Name: var name } } => $"'{name}' is declared with 'let'; declare it with 'var' to allow changes",
        BoundVariableExpression => null,
        BoundElementExpression => null,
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
    /// member or element belongs to, and then its arguments, are evaluated by declarations that are
    /// added to <paramref name="statements"/>. A variable that an <c>in</c> parameter refers to stays
    /// the same variable.
    /// </summary>
    private static AssignmentTarget EvaluateOnce(SyntaxNode syntax, AssignmentTarget target, List<BoundStatement> statements)
    {
        switch (target)
        {
            case MemberTarget { Receiver: { } receiver } member:
                return member with { Receiver = Places.StoreObject(syntax, receiver, statements) };
            case ElementTarget element:
                return element with
                {
                    Array = Places.StoreObject(syntax, element.Array, statements),
                    Index = Places.StoreArgument(syntax, element.Index, TypeSymbol.Int, statements),
                };
            case IndexerTarget indexer:
                var parameters = indexer.Indexer.Parameters;
                return indexer with
                {
                    Receiver = Places.StoreReceiver(syntax, indexer.Receiver, statements),
                    Arguments = [.. indexer.Arguments.Select((argument, i) => parameters[i].IsIn && Places.HasAddress(argument)
                        ? Places.StoreReference(syntax, argument, statements)
                        : Places.StoreArgument(syntax, argument, parameters[i].Type, statements))],
                };
            default:
                return target;
        }
    }

    /// <summary>
    /// Reads <paramref name="target"/>, a result of <see cref="EvaluateOnce"/>.
    /// </summary>
    private static BoundExpression Read(SyntaxNode syntax, AssignmentTarget target) => target switch
    {
        VariableTarget { Variable: var variable } => new BoundVariableExpression(syntax, variable),
        MemberTarget { Member: var member, Receiver: var receiver } => ReadMember(syntax, member, receiver is null ? null : Places.Copy(receiver)),
        ElementTarget { Array: var array, Index: var index } => new BoundElementExpression(syntax, Places.Copy(array), Places.Copy(index)),
        IndexerTarget indexer => ReadIndexer(syntax, indexer with { Receiver = Places.Copy(indexer.Receiver), Arguments = [.. indexer.Arguments.Select(Places.Copy)] }),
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
        ElementTarget { Array: var array, Index: var index } => new BoundElementAssignmentStatement(syntax, array, index, value),
        IndexerTarget { Property.Setter.Method: { } setter, Receiver: var receiver, Arguments: var arguments }
            => new BoundExpressionStatement(syntax, new BoundCallExpression(syntax, setter, [.. arguments, value], receiver: receiver)),
        _ => throw new UnreachableException($"Unexpected target '{target}'."),
    };

    /// <summary>
    /// The span covering a multi-token operator such as <c>+=</c> or <c>++</c>.
    /// </summary>
    private static TextSpan SpanOf(ImmutableArray<Lexer.Token> tokens)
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

    /// <summary>An element of an array.</summary>
    /// <param name="ElementType">The type of the elements.</param>
    /// <param name="Array">The array.</param>
    /// <param name="Index">The index, an <c>Int</c>.</param>
    private sealed record ElementTarget(TypeSymbol ElementType, BoundExpression Array, BoundExpression Index) : AssignmentTarget(ElementType);

    /// <summary>What a .NET indexer gives access to, which may have no getter or setter that a program can use.</summary>
    /// <param name="Indexer">The indexer.</param>
    /// <param name="Receiver">The value that is indexed.</param>
    /// <param name="Arguments">The arguments, one for each parameter, in order.</param>
    private sealed record IndexerTarget(MetadataIndexer Indexer, BoundExpression Receiver, ImmutableArray<BoundExpression> Arguments)
        : AssignmentTarget(Indexer.Property.Type)
    {
        /// <summary>Gets the property that the indexer is in metadata.</summary>
        public MetadataProperty Property => Indexer.Property;
    }
}
