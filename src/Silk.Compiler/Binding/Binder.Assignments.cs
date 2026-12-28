using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Assignments, compound assignments, and <c>++</c> and <c>--</c>: what can be assigned, and the
/// order in which a member and the value for it are evaluated (rule 6.9.5). A struct that a
/// property holds is changed in a copy, which is then stored back (rule 4.4.2). An assignment to a safe
/// call happens only if there is a receiver (rule 6.9.3.1).
/// </summary>
internal sealed partial class Binder
{
    private BoundStatement BindAssignmentStatement(AssignmentStatement syntax, BindingContext context)
    {
        var statement = BindAssignment(syntax, context);
        RecordChange(syntax, syntax.Target, context);
        return statement;
    }

    private BoundStatement BindAssignment(AssignmentStatement syntax, BindingContext context)
    {
        var assignment = AssignmentOperatorTable.ByKind[syntax.Kind];
        var target = BindAssignmentTarget(syntax.Target, SpanOf(syntax.OperatorTokens), context, isRead: assignment.Compound is not null);
        var valueContext = AfterTarget(syntax.Target, context);
        if (target is null)
        {
            // The value is bound only for its own errors, those that it has whatever the type of the target is.
            BindExpression(syntax.Value, valueContext, ExpressionUse.Expecting(TypeSymbol.Error));
            return new BoundExpressionStatement(syntax, new BoundErrorExpression(syntax));
        }

        var safe = target as SafeTarget;
        target = safe?.Target ?? target;
        List<BoundStatement> statements = [];
        List<BoundStatement> stores = [];
        // `x op= e` means `x = x op e`, so only a plain assignment converts e to x's type.
        if (assignment.Compound is not { } compound)
        {
            var value = BindExpression(syntax.Value, valueContext, ExpressionUse.Expecting(target.ConvertedType));
            if (value.Type is NullableTypeSymbol && target.ConvertedType is NullableTypeSymbol)
                RecordNullableAssigned(target);
            var assigned = BindConversion(value, target.ConvertedType);
            if (ChangesCopy(target))
            {
                // Nothing between a variable and the assignment changes it.
                target = EvaluateOnce(syntax, target, statements);
                if (assigned is not (BoundVariableExpression or BoundParameterExpression))
                    assigned = Places.StoreArgument(syntax, assigned, target.ConvertedType, statements);
                target = ReadCopies(syntax, target, statements, stores);
            }

            statements.Add(Assign(syntax, target, assigned));
        }
        else
        {
            var changesCopy = ChangesCopy(target);
            target = ReadCopies(syntax, EvaluateOnce(syntax, target, statements), statements, stores);
            var value = BindConversion(
                BindBinaryOperator(syntax, compound, SpanOf(syntax.OperatorTokens), assignment.Spelling,
                    Read(syntax.Target, target, changesCopy), BindExpression(syntax.Value, valueContext), context),
                target.Type);

            // The tree has the target already, so the error stands only for the value.
            if (value is BoundErrorExpression)
                value = new BoundErrorExpression(syntax.Value);
            statements.Add(Assign(syntax, target, value));
        }

        statements.AddRange(stores);
        if (safe is not null)
            return new BoundExpressionStatement(syntax, new BoundSafeCallExpression(syntax, safe.Receiver, safe.Present, new BoundBlockExpression(syntax, statements, value: null)));

        return statements is [var only] ? only : new BoundBlockStatement(syntax, statements);
    }

    /// <summary>
    /// Binds <c>++</c> or <c>--</c>. On a member it reads the member, applies the operator and
    /// assigns the result, and its value is held in a local, so the member is not read again.
    /// </summary>
    private BoundExpression BindIncrementExpression(UnaryExpression syntax, BindingContext context, ExpressionUse use)
    {
        var around = _incremented;
        _incremented = syntax.Operand;
        var target = BindAssignmentTarget(syntax.Operand, SpanOf(syntax.OperatorTokens), context, isRead: true);
        _incremented = around;
        if (target is null || target.ReadType == TypeSymbol.Error)
            return new BoundErrorExpression(syntax);

        var op = OperatorTable.LookupUnary(syntax.Kind, target.ReadType);
        if (op is null)
        {
            ReportUnaryOperator(syntax.Kind, SpanOf(syntax.OperatorTokens), target.ReadType, [NoteOnNullTarget(syntax, target.ReadType, use, context)], otherNotes: []);
            return new BoundErrorExpression(syntax);
        }

        if (syntax.Operand is MemberAccessExpression { IsSafeNavigation: true } or IndexExpression { IsSafeNavigation: true })
        {
            // An assignment has no value, and the sum of a narrow integer and 1 is an 'Int'.
            var @operator = OperatorOfIncrement(syntax);
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.IncrementOfSafeCall, SpanOf(syntax.OperatorTokens), $"{@operator}{@operator}",
                use.IsValueUsed || target.ReadType.IsNarrowInteger ? "check for null first" : $"write '{TextOf(syntax.Operand)} {@operator}= 1'");
            return new BoundErrorExpression(syntax);
        }

        if (target is VariableTarget { Variable: var variable })
            return new BoundIncrementExpression(syntax, variable, op);

        List<BoundStatement> statements = [];
        List<BoundStatement> stores = [];
        var changesCopy = ChangesCopy(target);
        target = ReadCopies(syntax, EvaluateOnce(syntax, target, statements), statements, stores);
        var read = Read(syntax, target, changesCopy);
        if (!use.IsValueUsed)
        {
            statements.Add(Assign(syntax, target, new BoundUnaryExpression(syntax, op, read)));
            return new BoundBlockExpression(syntax, [.. statements, .. stores], value: null);
        }

        // The value is the one read for the postfix forms, and the one assigned for the prefix ones.
        var isPrefix = syntax.Kind is UnaryOperatorKind.PrefixIncrement or UnaryOperatorKind.PrefixDecrement;
        var value = new VariableSymbol("<value>", target.ReadType);
        statements.Add(new BoundVariableDeclaration(syntax, value, isPrefix ? new BoundUnaryExpression(syntax, op, read) : read));
        BoundExpression assigned = new BoundVariableExpression(syntax, value);
        statements.Add(Assign(syntax, target, isPrefix ? assigned : new BoundUnaryExpression(syntax, op, assigned)));
        return new BoundBlockExpression(syntax, [.. statements, .. stores], new BoundVariableExpression(syntax, value));
    }

    /// <summary>Gets the <c>+</c> or <c>-</c> of <paramref name="syntax"/>, a <c>++</c> or <c>--</c>.</summary>
    private static char OperatorOfIncrement(UnaryExpression syntax)
        => syntax.Kind is UnaryOperatorKind.PrefixIncrement or UnaryOperatorKind.PostfixIncrement ? '+' : '-';

    /// <summary>
    /// Binds the target of an assignment, or of <c>++</c> or <c>--</c>: a <c>var</c> local, a
    /// <c>let</c> declared without an initializer, a property of a type of the program, a property, field or
    /// indexer of a .NET type, an element of an array, <c>self</c>, or one of these members and elements in a safe call.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <param name="operator">Where the operator is.</param>
    /// <param name="context">The context of the assignment.</param>
    /// <param name="isRead">
    /// Whether the target is read too, which a <c>let</c> cannot be before its assignment. Flow
    /// analysis checks that a <c>let</c> is assigned only once.
    /// </param>
    /// <returns>The target, or <see langword="null"/> when an error says why it cannot be assigned.</returns>
    private AssignmentTarget? BindAssignmentTarget(Expression target, TextSpan @operator, BindingContext context, bool isRead)
    {
        var around = _use;
        _use = (target, isRead ? UseKind.Update : UseKind.Assignment);
        var bound = BindAssignmentTargetCore(target, @operator, context, isRead);
        _use = around;
        RecordEnd(target, bound?.Type ?? TypeSymbol.Error, context);
        return bound;
    }

    private AssignmentTarget? BindAssignmentTargetCore(Expression target, TextSpan @operator, BindingContext context, bool isRead)
    {
        switch (target)
        {
            case IdentifierExpression identifier:
                return BindNameTarget(identifier, context, isRead);
            case MemberAccessExpression { IsSafeNavigation: true } safe:
                return BindSafeTarget(safe.Target, safe.OperatorToken, context, safe.Name, present => ResolveMemberOfValue(safe, TypeOfMembers(new ValueMeaning(present)), present, present, context) is { } resolved
                    ? BindMemberTarget(safe, resolved, isRead, context)
                    : null);
            case IndexExpression { IsSafeNavigation: true } safe:
                return BindSafeTarget(safe.Target, safe.OpenBracket, context, memberName: null, present
                    => BindSubscriptTarget(safe, ResolveSubscriptOf(present, safe, context), isRead, context));
            case MemberAccessExpression member:
                return ResolveMember(member, memberName: null, context) is { } meaning ? BindMemberTarget(member, meaning, isRead, context) : null;
            case IndexExpression index:
                return BindSubscriptTarget(index, ResolveSubscript(index, context), isRead, context);
            case SelfExpression self:
                return BindSelfTarget(self, @operator, context, isRead);
            case SuperExpression super:
                _ = BindSuperExpression(super, context, isMemberUsed: false);
                return null;
            case ImplicitMemberExpression member:
                _diagnostics.Report(DiagnosticDescriptors.Binder.MemberOfUnknownType, member.Span, member.Name, AdviceOnUnknownType(member, call: null));
                return null;
        }

        _diagnostics.Report(DiagnosticDescriptors.Binder.InvalidAssignmentTarget, target.Span);
        return null;
    }

    /// <summary>
    /// Binds the target that <paramref name="syntax"/>, which was found to mean <paramref name="meaning"/>, is, or reports why
    /// it cannot be assigned.
    /// </summary>
    private MemberTarget? BindMemberTarget(MemberAccessExpression syntax, Meaning meaning, bool isRead, BindingContext context)
    {
        switch (meaning)
        {
            case ValueMemberMeaning { Member: PropertySymbol property, Receiver: { } owner }:
                var count = _diagnostics.Count;
                var assignable = BindPropertyTarget(syntax.MemberName.Span, syntax, property, owner, isRead, context);
                if (assignable is null)
                    ForgetErrorsOfUnknownMember(syntax, owner, count, context);
                return assignable;
            case ValueMemberMeaning { Member: MetadataValueMember assigned, Receiver: var receiver }:
                receiver = OnObjectToSet(assigned, receiver, isRead);
                return CheckCanAssign(syntax, assigned, receiver, isRead, context) ? TargetOf(assigned, receiver, context) : null;
            case NamedType or NamespaceMeaning:
                ReportNotAValue(meaning, syntax, context);
                return null;
            case MethodMeaning { Receiver: var called } when MayUseUnknownMember(syntax, called, context):
                return null;
            default:
                _diagnostics.Report(DiagnosticDescriptors.Binder.InvalidAssignmentTarget, syntax.Span);
                return null;
        }
    }

    /// <summary>
    /// Creates the target <paramref name="member"/> of <paramref name="receiver"/>. A property that several interfaces of the
    /// receiver declare takes null only if each of them does (rule 10.1.1), whichever is used. On <c>super</c>, only the one
    /// that runs counts.
    /// </summary>
    private MemberTarget TargetOf(ValueMemberSymbol member, BoundExpression? receiver, BindingContext context)
    {
        var target = new MemberTarget(member, receiver);
        if (receiver is null or { Syntax: SuperExpression }
            || member.ContainingType is not { IsInterface: true }
            || member.AssignedType is not NullableTypeSymbol { IsValueType: false, UnderlyingType: var withoutNull })
        {
            return target;
        }

        var type = NamedTypeOf(receiver.Type);
        IEnumerable<ValueSymbol> declarations = InheritingTypeOf(type) is { } inheriting ? EffectiveMembersOf(inheriting, member.Name, isSuper: false, UseSite.Of(receiver, context.Scope))
            : type.Definition is { IsInterface: true } dotNet ? FindPropertiesInInterfaces(dotNet, member.Name)
            : [];
        return declarations.Any(static declaration => declaration is ValueMemberSymbol { HasSetter: true, AssignedType: not NullableTypeSymbol })
            ? target with { Type = withoutNull }
            : target;
    }

    /// <summary>
    /// Checks that <paramref name="target"/>, the element or indexer that <paramref name="syntax"/> was found to refer to, if
    /// any, can be assigned, or reports why not.
    /// </summary>
    private AssignmentTarget? BindSubscriptTarget(IndexExpression syntax, AssignmentTarget? target, bool isRead, BindingContext context)
    {
        if (target is not IndexerTarget indexer)
            return target;

        indexer = indexer with { Receiver = OnObjectToSet(indexer.Indexer, indexer.Receiver, isRead) };
        return CheckCanAssign(syntax.OpenBracket.Span, syntax, indexer.Property, indexer.Receiver, isRead, context) ? indexer : null;
    }

    /// <summary>
    /// Binds the target <c>self</c>, which only <c>=</c> assigns, in a <c>mutating</c> member, or
    /// reports why it cannot be (rule 4.4.4).
    /// </summary>
    private SelfTarget? BindSelfTarget(SelfExpression syntax, TextSpan @operator, BindingContext context, bool isRead)
    {
        if (BindSelfExpression(syntax, context) is not BoundSelfExpression self)
            return null;

        if (self.Type is not StructSymbol type)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToSelf, syntax.Span, DescribeKind((DeclaredTypeSymbol)self.Type));
            return null;
        }

        if (context.IsConstruction)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToSelfInConstruction, syntax.Span, AdviceForSelfInConstruction(type, context));
            return null;
        }

        if (isRead)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.SelfNeedsPlainAssignment, @operator);
            return null;
        }

        return CheckCanChange(DiagnosticDescriptors.Binder.CannotChangeMember, syntax.Span, "self", syntax, self, context) ? new SelfTarget(type) : null;
    }

    /// <summary>
    /// Gets what a message advises instead of an assignment to <c>self</c> where the code at <paramref name="context"/> creates
    /// a <paramref name="type"/>: to assign the properties, or to pass the values to the constructor that has assigned each
    /// <c>let</c>. In an initializer block, a <c>let</c> that has its value from a parameter or its initializer rules out both.
    /// </summary>
    private static string AdviceForSelfInConstruction(StructSymbol type, BindingContext context)
    {
        const string AssignProperties = "; assign its properties instead";
        var delegates = context.IsInConstructorBody
            && (type.PrimaryConstructor is not null || context.Function is ConstructorSymbol { Syntax.Call: { IsDelegation: true } });
        if (delegates)
            return type.AllProperties.All(static property => property.IsMutable) ? AssignProperties : "; pass the values to 'self(...)' instead";

        return type.AllProperties.Any(property => !property.IsMutable && (property.Declaration is null || property.Declaration.Initializer is not null && !context.IsInConstructorBody))
            ? "" : AssignProperties;
    }

    /// <summary>
    /// Binds the target <paramref name="property"/> of <paramref name="receiver"/>, or reports why it
    /// cannot be assigned: it is a <c>let</c>, it has no setter that is visible, the struct may not
    /// change (rule 4.4), or a default value would change <c>self</c> (rule 4.16.4). The code that
    /// creates an object assigns the <c>let</c> properties that its class or struct declares through their
    /// backing fields, and flow analysis checks that it does so only once (rules 4.6.3 and 4.7.3).
    /// </summary>
    /// <param name="name">Where the property is named.</param>
    /// <param name="syntax">The use of the property.</param>
    /// <param name="property">The property.</param>
    /// <param name="receiver">The object or struct whose property it is, or <see langword="null"/> for one at the top level.</param>
    /// <param name="isRead">Whether the property is read too.</param>
    /// <param name="context">The context of the assignment.</param>
    private MemberTarget? BindPropertyTarget(
        TextSpan name, Expression syntax, PropertySymbol property, BoundExpression? receiver, bool isRead, BindingContext context)
    {
        // An abstract 'let' has no backing field (rule 4.10.1).
        var isInitialized = property is { IsMutable: false, HasBackingField: true }
            && !isRead
            && IsSelf(receiver)
            && context.IsConstruction
            && property.DeclaringType == context.EnclosingType;
        if (!property.IsMutable && !isInitialized)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToLet, name, property.Name);
            return null;
        }

        if (!property.HasSetter && !isInitialized)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToMember, name, QualifiedNameOf(property), "it has no setter");
            return null;
        }

        if (!isInitialized && DescribeHiddenSetter(property, receiver, context) is { } visibility)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToMember, name, QualifiedNameOf(property), $"its setter is {visibility}");
            return null;
        }

        if (property.Type == TypeSymbol.Error)
            return null;

        if (isInitialized)
            return new MemberTarget(property.BackingField, WithoutSmartCast(receiver!));

        receiver = OnObjectToSet(property, receiver, isRead);
        return !MustChange(receiver, property.Setter)
            || CheckCanChange(DiagnosticDescriptors.Binder.CannotChangeMember, name, property.Name, syntax, receiver, context)
            ? TargetOf(StorageOf(property, receiver, context), receiver, context)
            : null;
    }

    /// <summary>
    /// Binds the target that a name alone is: a local, or a property of the type that the code is
    /// in or of the top level, or reports why it cannot be assigned if no error at its declaration says
    /// so already.
    /// </summary>
    private AssignmentTarget? BindNameTarget(IdentifierExpression identifier, BindingContext context, bool isRead)
    {
        var count = _diagnostics.Count;
        var target = FindNameTarget(identifier, context, isRead);
        if (target is null)
            ForgetErrorsOfUnknownMember(identifier, receiver: null, count, context);
        return target;
    }

    private AssignmentTarget? FindNameTarget(IdentifierExpression identifier, BindingContext context, bool isRead)
    {
        switch (LookUpValue(identifier, context))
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
            // It can be assigned (rule 6.9.2), but was reported at its declaration as not yet supported.
            case ParameterSymbol { IsRef: true }:
                return null;
            case ParameterSymbol parameter:
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToParameter, identifier.Span, parameter.Name,
                    context.CanDeclareLocal ? "; copy it into a 'var' first" : "");
                return null;
            case PropertySymbol property:
                _ = TypeOf(property, identifier.Span);
                return TryBindOwner(property, identifier, context, out var self)
                    ? BindPropertyTarget(identifier.Span, identifier, property, self, isRead, context)
                    : null;
            case MetadataValueMember member:
                return ResolveInheritedMember(member, identifier, context) is { Receiver: var owner }
                    && CheckCanAssign(identifier.Identifier.Span, identifier, member, owner, isRead, context)
                    ? TargetOf(member, owner, context)
                    : null;
            case BackingFieldSymbol { IsReadOnly: true, Property.Name: var name }:
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToFieldOfLet, identifier.Span, name);
                return null;
            case BackingFieldSymbol { Property: var backed } field:
                var holder = OwnerOfField(backed, identifier, context);
                return TypeOf(backed, identifier.Span) != TypeSymbol.Error
                    && (holder is null || CheckCanChange(DiagnosticDescriptors.Binder.CannotChangeMember, identifier.Span, identifier.Name, identifier, holder, context))
                    ? new MemberTarget(field, holder)
                    : null;
            case null when ReportNameOfNoMember(identifier.Name, identifier.Span, context):
            case FunctionSymbol function when !IsMethod(function) && ReportNameOfNoMember(identifier.Name, identifier.Span, context):
                return null;
            case null when FindTypeOrNamespace(identifier.Name, context.Scope) is { } meaning:
                ReportNotAValue(meaning, identifier, context);
                return null;
            case null:
                // Only a member that may change a struct assigns 'self', and not as it creates the struct (rule 4.4.4).
                var canAssignSelf = context is { EnclosingType: StructSymbol, IsConstruction: false } && !isRead && FindReasonNotToChangeSelf(context) is null;
                var keyword = canAssignSelf ? FindKeywordMeantBy(identifier.Name, memberName: null, context) : null;
                ReportUndefinedName(DiagnosticDescriptors.Binder.UndefinedIdentifier, identifier, identifier.Span, identifier.Name, context, keyword);
                return null;
            default:
                _diagnostics.Report(DiagnosticDescriptors.Binder.InvalidAssignmentTarget, identifier.Span);
                return null;
        }
    }

    /// <summary>
    /// Checks what the other <c>CheckCanAssign</c> does for <paramref name="member"/>, which <paramref name="syntax"/> names
    /// after a dot. Nothing is reported if a member that is not known may be meant.
    /// </summary>
    private bool CheckCanAssign(MemberAccessExpression syntax, MetadataValueMember member, BoundExpression? receiver, bool isRead, BindingContext context)
    {
        var count = _diagnostics.Count;
        if (CheckCanAssign(syntax.MemberName.Span, syntax, member, receiver, isRead, context))
            return true;

        ForgetErrorsOfUnknownMember(syntax, receiver, count, context);
        return false;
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
    /// <param name="context">The context of the assignment.</param>
    private bool CheckCanAssign(
        TextSpan name, Expression syntax, MetadataValueMember member, BoundExpression? receiver, bool isRead, BindingContext context)
    {
        if (!CheckSetterlessOfSuper(member, receiver, name))
            return false;

        if (FindReasonNotToAssign(member, receiver, context) is { } reason)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.CannotAssignToMember, name, $"{member.DeclaringType.SilkName}.{member.MemberName}", reason);
            return false;
        }

        if (!CheckAccessorOfSuper(name, member, receiver, static property => property.Setter))
            return false;

        if (member is MetadataProperty { Setter.Method: { Obstacle: { } obstacle } blocked })
        {
            ReportObstacle(name, blocked.DeclaringType, member.MemberName, obstacle);
            return false;
        }

        if (isRead && !CheckCanRead(name, member, receiver, context))
            return false;

        if (MustChange(receiver, (member as MetadataProperty)?.Setter?.Method)
            && !CheckCanChange(DiagnosticDescriptors.Binder.CannotChangeMember, name, member.MemberName, syntax, receiver, context))
        {
            return false;
        }

        ReportUsageNotices(member, name, isRead, isAssigned: true);
        return true;
    }

    /// <summary>
    /// Checks that <paramref name="value"/>, a struct or <c>self</c>, may change where it is, or reports
    /// why it may not (rules 4.4 and 4.16.4), or that the change is not yet supported. Why it may not is not
    /// reported if it may be in a member that is not known. It also reports what the setters that store a
    /// changed copy back tell a program that uses them.
    /// </summary>
    /// <param name="error">The error about what would change it, whose arguments are its name and the reason.</param>
    /// <param name="span">Where the error is reported.</param>
    /// <param name="name">The name of what would change it: the member that is assigned, <c>self</c> or a method.</param>
    /// <param name="syntax">The use of the member.</param>
    /// <param name="value">The struct, or <c>self</c>.</param>
    /// <param name="context">The context of the use.</param>
    private bool CheckCanChange(
        DiagnosticDescriptor error, TextSpan span, string name, Expression syntax, BoundExpression value, BindingContext context)
    {
        if (FindReasonNotToChange(value, context) is { } reason)
        {
            if (MayBeInUnknownMember(value, context))
                return false;

            switch (reason)
            {
                case { Accessor: { } accessor } when accessor == accessor.Property.Getter:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.GetterChangesStruct, span, accessor.Property.Name);
                    break;
                case { Accessor: { } accessor }:
                    _settersMissingMutating.Add(accessor);
                    break;
                case { Nullable: { } nullable }:
                    ReportChangeInNullable(nullable, context);
                    break;
                case { Text: { } text }:
                    _diagnostics.Report(error, span, name, text);
                    break;
            }

            return false;
        }

        BoundCallExpression[] reads = [.. Places.FindPropertiesToStore(value)];
        if (reads.Any(static read => read.Property is { IsIndexer: true }))
        {
            ReportUnsupported(syntax.Span, "Changing a struct through a .NET indexer");
            return false;
        }

        foreach (var read in reads)
        {
            if (read is { Property.Setter.Method: { Obstacle: { } obstacle } blocked })
            {
                ReportObstacle(NameIn(read), blocked.DeclaringType, read.Property.MemberName, obstacle);
                return false;
            }
        }

        // What the property and its getter say has been reported where it is read.
        foreach (var read in reads)
        {
            if (read.Property is { Setter.Method: { } setter } property)
                ReportUsageNotices(setter.UsageNotices.Except(property.UsageNotices).Except(property.Getter?.Method?.UsageNotices ?? []), NameIn(read), property.MemberName);
        }

        return true;

        static TextSpan NameIn(BoundCallExpression read)
            => read.Syntax switch
            {
                MemberAccessExpression member => member.MemberName.Span,
                IdentifierExpression inherited => inherited.Identifier.Span,
                _ => throw new UnreachableException("A .NET property is used by its name."),
            };
    }

    /// <summary>
    /// Reports that the struct in <paramref name="nullable"/> cannot change, and says to copy it where a local can be declared, and to
    /// assign the changed copy back if the value can be assigned. A check for null helps only if the value is smart-cast by it. If it
    /// cannot be assigned because it is part of a struct in another nullable value, that one is what must be copied.
    /// </summary>
    private void ReportChangeInNullable(NullableValue nullable, BindingContext context)
    {
        while (true)
        {
            var value = nullable.Value is BoundVariableExpression { Variable: { IsCopyOfNullable: true } present } ? _nullableReceivers[present] : nullable.Value;
            var place = WithoutSmartCast(value) is BoundSafeCallExpression safe ? safe.Access : FindConvertedAccess(value) ?? WithoutSmartCast(value);
            var reason = FindReasonNotToChange(place, context);
            if (reason?.Nullable is not { } outer)
            {
                var isSmartCast = FindChangeableValue(value, context) is (_, null);
                _diagnostics.Report(DiagnosticDescriptors.Binder.CannotChangeNullable, nullable.Syntax.Span, TextOf(nullable.Syntax), nullable.Type.Name,
                    context.CanDeclareLocal
                        ? $"; copy its value to a 'var' with '!!'{(isSmartCast ? " or after a null check" : "")}{(reason is null ? ", change the copy and assign it back" : ", and change the copy")}"
                        : "");
                return;
            }

            nullable = outer;
        }
    }

    /// <summary>
    /// Gets whether <paramref name="value"/>, which cannot change, may be in a property or field that is not known, so that the
    /// reason may not apply. It looks from <paramref name="value"/> to the left, as long as what holds it cannot change either.
    /// What is further left accepts the change.
    /// </summary>
    private bool MayBeInUnknownMember(BoundExpression? value, BindingContext context)
    {
        while (value is { Syntax: Expression use } && FindReasonNotToChange(value, context) is not null)
        {
            var receiver = WithoutSmartCast(value) switch
            {
                BoundFieldExpression field => field.Receiver,
                BoundCallExpression call when call.Function is AccessorSymbol || call.Property is not null => call.Receiver,
                _ => null,
            };
            if (MayUseUnknownMember(use, receiver, context))
                return true;
            value = MustChange(receiver, setter: null) ? receiver : null;
        }

        return false;
    }

    /// <summary>
    /// Gets why the code at <paramref name="context"/> cannot assign <paramref name="member"/>, whatever holds it, or
    /// <see langword="null"/> if it can.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <param name="receiver">The value whose member it is, or <see langword="null"/> for a static one.</param>
    /// <param name="context">The context of the assignment.</param>
    /// <param name="isNamed">Whether the reason names the member, because the error is about another one.</param>
    private static string? FindReasonNotToAssign(MetadataValueMember member, BoundExpression? receiver, BindingContext context, bool isNamed = false)
    {
        var site = UseSite.Of(receiver, context.Scope);
        var subject = !isNamed ? "it" : member is MetadataProperty { IsIndexer: false } ? $"property '{member.Name}'" : $"'{member.MemberName}'";
        // As in C#, one that comes from an interface is not a property of the object that is created (rule 4.7.3).
        var isCreated = IsSelf(receiver) && context.CanSetInitProperties && !member.DeclaringType.IsInterface;
        return member switch
        {
            MetadataProperty { Setter: null } => $"{subject} has no setter",
            MetadataProperty { Setter: { } hidden } property when !IsVisible(hidden, site)
                => $"{(isNamed ? $"the setter of {subject}" : "its setter")} is {DescribeVisibility(property, static declared => declared.Setter, site)}",
            MetadataProperty { Setter.Method.IsInitOnly: true } when !isCreated => $"{subject} can only be set while the object is created",
            MetadataField { IsConstant: true } => $"{subject} is a constant",
            MetadataField { IsReadOnly: true } => $"{subject} is a read-only field",
            _ => null,
        };
    }

    /// <summary>
    /// Gets why <paramref name="value"/>, a struct or <c>self</c>, cannot change, or <see langword="null"/> if it
    /// is in a place where it may (rule 4.4), which an object always is, or is a copy that could be stored back through a
    /// property or an indexer (rule 4.4.2). Of several reasons, it is the first from the left.
    /// </summary>
    private Unchangeable? FindReasonNotToChange(BoundExpression value, BindingContext context) => value switch
    {
        BoundCastExpression { Kind: CastKind.InPlace } => null,
        BoundVariableExpression { Variable: { IsCopyOfNullable: true, Type: var type }, Syntax: Expression held }
            => new Unchangeable(new NullableValue(WithoutParentheses(held), MadeNullable(type), value)),
        BoundCastExpression { Kind: CastKind.Known, Operand: BoundVariableExpression { Variable.IsCopyOfNullable: true } copy } => FindReasonNotToChange(copy, context),
        // A cast 'x as T' makes the same node, but gives a temporary copy, as one of a value that is never null does.
        BoundNotNullExpression { Syntax: UnaryExpression { Operand: var held }, Operand: var operand }
            => new Unchangeable(new NullableValue(WithoutParentheses(held), operand.Type, operand)),
        BoundVariableExpression { Variable: { IsLoopVariable: true, Name: var name } } => $"'{name}' is a loop variable; copy it into a 'var' first",
        BoundVariableExpression { Variable: { IsMutable: false, Name: var name } } => DeclaredWithLet(name),
        BoundVariableExpression => null,
        BoundCastExpression { Kind: CastKind.Known, Operand: BoundVariableExpression { Variable.Name: var name } } => SmartCastFromLet(name),
        BoundCastExpression { Kind: CastKind.Known, Operand: BoundCallExpression { Function: AccessorSymbol { Property.Name: var name } } } => SmartCastFromLet(name),
        BoundCastExpression { Kind: CastKind.Known, Operand: BoundFieldExpression { Field: BackingFieldSymbol { Property.Name: var name } } } => SmartCastFromLet(name),
        BoundCastExpression { Kind: CastKind.Known, Operand: BoundParameterExpression parameter } => FindReasonNotToChange(parameter, context),
        BoundCastExpression { Kind: CastKind.Known, Type.IsValueType: true, Operand: BoundSelfExpression } when context.DefaultOf is null
            => "it belongs to a copy of 'self'; copy 'self' into a 'var' first",
        BoundCastExpression { Kind: CastKind.Known, Operand: BoundSelfExpression self } => FindReasonNotToChange(self, context),
        BoundElementExpression => null,
        BoundParameterExpression { Parameter.IsRef: true } => null,
        BoundParameterExpression { Parameter.Name: var name } => $"'{name}' is a parameter; copy it into a 'var' first",
        BoundSelfExpression => FindReasonNotToChangeSelf(context),
        BoundFieldExpression { Field: MetadataField field, Receiver: var receiver }
            => FindReasonNotToChangeOwner(receiver, context) ?? FindReasonNotToAssign(field, receiver, context, isNamed: true),
        BoundFieldExpression { Field: BackingFieldSymbol { Property: var property }, Receiver: var receiver }
            => FindReasonNotToChangeOwner(receiver, context) ?? FindReasonNotToChangeProperty(property, receiver, context),
        BoundCallExpression { Function: AccessorSymbol { Property: var property }, Receiver: var receiver }
            => FindReasonNotToChangeOwner(OnObjectToSet(property, receiver, isRead: true), context, property.Setter) ?? FindReasonNotToChangeProperty(property, receiver, context),
        BoundCallExpression { Property: { } property, Receiver: var receiver }
            => FindReasonNotToChangeOwner(OnObjectToSet(property, receiver, isRead: true), context, property.Setter?.Method) ?? FindReasonNotToAssign(property, receiver, context, isNamed: true),
        BoundCallExpression => "it belongs to a copy returned by a call",
        _ => "it belongs to a temporary copy",
    };

    private static Unchangeable? FindReasonNotToChangeProperty(PropertySymbol property, BoundExpression? receiver, BindingContext context) => property switch
    {
        { IsMutable: false } => DeclaredWithLet(property.Name),
        { HasSetter: false } => $"property '{property.Name}' has no setter",
        _ when DescribeHiddenSetter(property, receiver, context) is { } visibility => $"the setter of property '{property.Name}' is {visibility}",
        _ => null,
    };

    /// <summary>
    /// Says why the code at <paramref name="context"/> cannot use the setter of <paramref name="property"/> on
    /// <paramref name="receiver"/> (see <see cref="DescribeVisibility(IEnumerable{HiddenMember}, UseSite)"/>), or returns
    /// <see langword="null"/> if it can. At the top level there is no receiver.
    /// </summary>
    private static string? DescribeHiddenSetter(PropertySymbol property, BoundExpression? receiver, BindingContext context)
    {
        var site = UseSite.Of(receiver, context.Scope);
        return IsVisible(property.SetterVisibility, property.DeclaringType, site) ? null : DescribeVisibility(FindSetters(), site);

        IEnumerable<HiddenMember> FindSetters()
        {
            for (ValueMemberSymbol? declared = property; declared is { ContainingType: not null }; declared = (declared as PropertySymbol)?.Overridden)
                yield return new HiddenMember(OwnerOf(declared), declared.SetterVisibility.Keyword, declared as PropertySymbol);
        }
    }

    /// <summary>
    /// Gets the name of <paramref name="property"/> in a message, after that of its type if it has one.
    /// </summary>
    private static string QualifiedNameOf(PropertySymbol property)
        => property.DeclaringType is { } type ? $"{type.Name}.{property.Name}" : property.Name;

    private static string DeclaredWithLet(string name) => $"'{name}' is declared with 'let'; declare it with 'var' to allow changes";

    // A 'var' would not be smart-cast.
    private static string SmartCastFromLet(string name) => $"'{name}' is declared with 'let'; copy it into a 'var' first";

    /// <summary>
    /// Gets why the code at <paramref name="context"/> cannot change <c>self</c>, or
    /// <see langword="null"/> if it creates the value, or is in the body of a member that is <c>mutating</c>, or may be
    /// because it has an unknown modifier, or of any member of a class or an interface. One that overrides a method of <c>Any</c>
    /// cannot be <c>mutating</c> (rule 4.4.6).
    /// </summary>
    private Unchangeable? FindReasonNotToChangeSelf(BindingContext context) => context switch
    {
        { DefaultOf: not null } => "a default value cannot change 'self'",
        { Function.IsMutating: true } or { Function.Declaration.HasUnknownModifier: true } or { IsConstruction: true } or { EnclosingType: ClassSymbol or InterfaceSymbol } => null,
        { Function: AccessorSymbol accessor } => new Unchangeable(accessor),
        { Function: MethodSymbol { ExplicitName: null } method } when HasSignatureOfAny(method)
            => $"'{method.DisplayName}' must not change the struct; to change a copy, copy 'self' into a 'var' first",
        { Function.DisplayName: var method } => $"'{method}' is not 'mutating'; mark it 'mutating' to allow changes",
    };

    /// <summary>
    /// Gets why a member of <paramref name="receiver"/> cannot be assigned, through
    /// <paramref name="setter"/> if it has one, as far as the receiver is concerned.
    /// </summary>
    private Unchangeable? FindReasonNotToChangeOwner(BoundExpression? receiver, BindingContext context, FunctionSymbol? setter = null)
        => MustChange(receiver, setter) ? FindReasonNotToChange(receiver, context) : null;

    /// <summary>
    /// Gets whether a member of <paramref name="receiver"/> can be assigned, through
    /// <paramref name="setter"/> if it has one, only if the receiver may change (rule 4.4). A struct
    /// must, unless the setter does not change it. An object or a type need not, except that
    /// <c>self</c> does not change in a default value (rule 4.16.4).
    /// </summary>
    private static bool MustChange([NotNullWhen(true)] BoundExpression? receiver, FunctionSymbol? setter)
        => receiver is { Type: { IsValueType: true } type } ? setter is null || Places.ChangesOwner(setter, type) : IsSelf(receiver);

    /// <summary>
    /// Gets whether <paramref name="value"/> is <c>self</c>, smart-cast or not.
    /// </summary>
    private static bool IsSelf([NotNullWhen(true)] BoundExpression? value) => value is not null && WithoutSmartCast(value) is BoundSelfExpression;

    /// <summary>
    /// Returns <paramref name="target"/> as one that can be read and then assigned: what the
    /// member or element belongs to, and then its arguments, are evaluated by declarations that are
    /// added to <paramref name="statements"/>. A variable that an <c>in</c> parameter refers to stays
    /// the same variable. The properties that hold a struct which changes are read later, by
    /// <see cref="ReadCopies"/>.
    /// </summary>
    private static AssignmentTarget EvaluateOnce(SyntaxNode syntax, AssignmentTarget target, List<BoundStatement> statements)
    {
        var changesCopy = ChangesCopy(target);
        switch (target)
        {
            case MemberTarget { Receiver: { } receiver } member:
                return member with
                {
                    Receiver = changesCopy ? Places.StoreOwner(syntax, receiver, statements) : Places.StoreObject(syntax, receiver, statements),
                };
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
                    Receiver = changesCopy
                        ? Places.StoreOwner(syntax, indexer.Receiver, statements)
                        : Places.StoreReceiver(syntax, indexer.Receiver, statements),
                    Arguments = [.. indexer.Arguments.Select((argument, i) => parameters[i].IsIn && Places.HasAddress(argument)
                        ? Places.StoreReference(syntax, argument, statements)
                        : Places.StoreArgument(syntax, argument, parameters[i].Type, statements))],
                };
            default:
                return target;
        }
    }

    /// <summary>
    /// Gets whether assigning <paramref name="target"/> changes a struct that a property
    /// holds, so that a copy of it is changed and stored back. A setter that does not change its
    /// struct needs no copy to be stored back.
    /// </summary>
    private static bool ChangesCopy(AssignmentTarget target)
    {
        var (receiver, setter) = target switch
        {
            MemberTarget { Member: PropertySymbol property } member => (member.Receiver, property.Setter),
            MemberTarget { Member: MetadataProperty property } member => (member.Receiver, property.Setter?.Method),
            MemberTarget member => (member.Receiver, null),
            IndexerTarget indexer => (indexer.Receiver, indexer.Property.Setter?.Method),
            _ => ((BoundExpression?)null, (FunctionSymbol?)null),
        };
        return MustChange(receiver, setter) && Places.IsCopyOfProperty(receiver);
    }

    /// <summary>
    /// Returns <paramref name="target"/>, a result of <see cref="EvaluateOnce"/>, with the copy that
    /// assigning it changes, if it does, held in a local that is declared in
    /// <paramref name="statements"/> and stored back by <paramref name="stores"/>.
    /// </summary>
    private static AssignmentTarget ReadCopies(SyntaxNode syntax, AssignmentTarget target, List<BoundStatement> statements, List<BoundStatement> stores)
        => target switch
        {
            _ when !ChangesCopy(target) => target,
            MemberTarget { Receiver: { } receiver } member => member with { Receiver = ReadCopy(syntax, receiver, statements, stores) },
            IndexerTarget indexer => indexer with { Receiver = ReadCopy(syntax, indexer.Receiver, statements, stores) },
            _ => throw new UnreachableException($"Unexpected target '{target}'."),
        };

    private static BoundExpression ReadCopy(SyntaxNode syntax, BoundExpression path, List<BoundStatement> statements, List<BoundStatement> stores)
    {
        var copies = new PropertyCopies(syntax, path);
        statements.AddRange(copies.Reads);
        stores.AddRange(copies.Stores);
        return copies.Targets[0];
    }

    /// <summary>
    /// Reads <paramref name="target"/>, a result of <see cref="ReadCopies"/>.
    /// </summary>
    /// <param name="syntax">The syntax of the read.</param>
    /// <param name="target">The target.</param>
    /// <param name="isInCopy">Whether the target is a member of a copy that is stored back.</param>
    private static BoundExpression Read(SyntaxNode syntax, AssignmentTarget target, bool isInCopy) => target switch
    {
        VariableTarget { Variable: var variable } => new BoundVariableExpression(syntax, variable),
        MemberTarget { Member: var member, Receiver: var receiver } => ReadMember(syntax, member, receiver is null ? null : CopyReceiver(receiver, member, isInCopy)),
        ElementTarget { Array: var array, Index: var index } => new BoundElementExpression(syntax, Places.Copy(array), Places.Copy(index)),
        IndexerTarget indexer => ReadIndexer(syntax, indexer with { Receiver = CopyReceiver(indexer.Receiver, indexer.Property, isInCopy), Arguments = [.. indexer.Arguments.Select(Places.Copy)] }),
        _ => throw new UnreachableException($"Unexpected target '{target}'."),
    };

    /// <summary>
    /// Returns a copy of <paramref name="receiver"/>, the place of a target, to read <paramref name="member"/> of.
    /// </summary>
    private static BoundExpression CopyReceiver(BoundExpression receiver, ValueMemberSymbol member, bool isInCopy)
        => isInCopy && member is MetadataProperty { Getter.Method: { } getter }
            ? Places.ReceiverOfGetter(Places.Copy(receiver), getter)
            : Places.Copy(receiver);

    /// <summary>
    /// Assigns <paramref name="value"/>, already of the target's type, to <paramref name="target"/>.
    /// </summary>
    private static BoundStatement Assign(SyntaxNode syntax, AssignmentTarget target, BoundExpression value) => target switch
    {
        VariableTarget { Variable: var variable } => new BoundAssignmentStatement(syntax, variable, value),
        SelfTarget { Struct: var type } => new BoundSelfAssignmentStatement(syntax, type, value),
        MemberTarget { Member: PropertySymbol { Setter: { } setter }, Receiver: var receiver }
            => new BoundExpressionStatement(syntax, new BoundCallExpression(syntax, setter, [value], receiver: receiver)),
        MemberTarget { Member: IFieldSymbol field, Receiver: var receiver } => new BoundFieldAssignmentStatement(syntax, field, receiver, value),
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
    /// Why a struct or <c>self</c> cannot change: what a message says after "because", an accessor
    /// that is not <c>mutating</c>, which has errors of its own (rule 4.22.2), or a nullable value that the struct is in.
    /// </summary>
    private sealed record Unchangeable
    {
        /// <summary>Creates the reason that <paramref name="text"/> says.</summary>
        public Unchangeable(string text) => Text = text;

        /// <summary>Creates the reason that <paramref name="accessor"/>, which the code is in, does not change its struct.</summary>
        public Unchangeable(AccessorSymbol accessor) => Accessor = accessor;

        /// <summary>Creates the reason that <paramref name="nullable"/> holds the struct.</summary>
        public Unchangeable(NullableValue nullable) => Nullable = nullable;

        /// <summary>Gets the accessor, or <see langword="null"/> if it is not why.</summary>
        public AccessorSymbol? Accessor { get; }

        /// <summary>Gets the nullable value, or <see langword="null"/> if it is not why.</summary>
        public NullableValue? Nullable { get; }

        /// <summary>Gets the text, or <see langword="null"/> if something else is why.</summary>
        public string? Text { get; }

        [return: NotNullIfNotNull(nameof(text))]
        public static implicit operator Unchangeable?(string? text) => text is null ? null : new Unchangeable(text);
    }

    /// <summary>A nullable value that holds a struct, which a safe call or <c>!!</c> uses.</summary>
    /// <param name="Syntax">The value, without parentheses.</param>
    /// <param name="Type">Its type.</param>
    /// <param name="Value">What it is bound to, or the local of a safe call (see <see cref="_nullableReceivers"/>).</param>
    private sealed record NullableValue(Expression Syntax, TypeSymbol Type, BoundExpression Value);

    /// <summary>
    /// What an assignment stores a value in.
    /// </summary>
    /// <param name="Type">The type of the values that can be assigned to it.</param>
    private abstract record AssignmentTarget(TypeSymbol Type)
    {
        /// <summary>Gets the type of the values that are read from it, which differs for some .NET members (rule 10.1.1).</summary>
        public virtual TypeSymbol ReadType => Type;

        /// <summary>Gets the type that an assigned value converts to: <see cref="Type"/>, but a .NET member takes more arrays (rule 10.1.4).</summary>
        public virtual TypeSymbol ConvertedType => Type;
    }

    /// <summary>A local.</summary>
    /// <param name="Variable">The local.</param>
    private sealed record VariableTarget(VariableSymbol Variable) : AssignmentTarget(Variable.Type);

    /// <summary>A property, field or element of <paramref name="Receiver"/> that is assigned only if that is not null.</summary>
    /// <param name="Target">What is assigned, which belongs to <paramref name="Present"/>.</param>
    /// <param name="Receiver">The value before the <c>?.</c> or <c>?[</c>.</param>
    /// <param name="Present">The local that holds the value of <paramref name="Receiver"/> once it is known not to be null.</param>
    private sealed record SafeTarget(AssignmentTarget Target, BoundExpression Receiver, VariableSymbol Present) : AssignmentTarget(Target.Type)
    {
        /// <inheritdoc/>
        public override TypeSymbol ReadType => Target.ReadType;
    }

    /// <summary>The struct that a <c>mutating</c> member is called on.</summary>
    /// <param name="Struct">Its type.</param>
    private sealed record SelfTarget(StructSymbol Struct) : AssignmentTarget(Struct);

    /// <summary>A property or field that can be assigned.</summary>
    /// <param name="Member">The member.</param>
    /// <param name="Receiver">The value whose member it is, or <see langword="null"/> for a static one.</param>
    private sealed record MemberTarget(ValueMemberSymbol Member, BoundExpression? Receiver) : AssignmentTarget(Member.AssignedType)
    {
        /// <inheritdoc/>
        public override TypeSymbol ReadType => Member.Type;

        /// <inheritdoc/>
        public override TypeSymbol ConvertedType => Member is MetadataValueMember { DeclaringType: var declaring } ? TypeTakenBy(declaring, Type) : Type;
    }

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
        : AssignmentTarget(Indexer.Property.AssignedType)
    {
        /// <inheritdoc/>
        public override TypeSymbol ReadType => Property.Type;

        /// <inheritdoc/>
        public override TypeSymbol ConvertedType => TypeTakenBy(Property.DeclaringType, Type);

        /// <summary>Gets the property that the indexer is in metadata.</summary>
        public MetadataProperty Property => Indexer.Property;
    }
}
