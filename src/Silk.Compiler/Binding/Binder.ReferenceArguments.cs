using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.MemberNames;

namespace Silk.Compiler.Binding;

/// <summary>
/// Arguments marked with <c>&amp;</c>, which pass a variable to a <c>ref</c> or <c>out</c>
/// parameter. A field of a struct that a property holds is one of a copy,
/// which the lowerer stores back after the call.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Binds what follows <c>&amp;</c>. Whether it is a variable that the parameter accepts is
    /// checked once the overload is chosen, by <see cref="BindReferenceArgument"/>. Only a property
    /// or indexer that cannot be read, which gives no value to choose with, is reported here.
    /// </summary>
    private BoundExpression BindReferenceOperand(Expression operand, BindingContext context)
    {
        _body.Forget(operand, context);
        var bound = BindReferenceOperandCore(operand, context with { Use = new(operand, UseKind.Reference) });
        RecordEnd(operand, bound.Type, context);
        return bound;
    }

    private BoundExpression BindReferenceOperandCore(Expression operand, BindingContext context)
    {
        switch (operand)
        {
            case MemberAccessExpression { IsSafeNavigation: false } member:
                switch (ResolveMember(member, memberName: null, context))
                {
                    case ValueMemberMeaning { Member: MetadataField field, Receiver: var receiver }:
                        return new BoundFieldExpression(member, field, receiver);
                    case ValueMemberMeaning { Member: MetadataProperty { Getter.Method.Obstacle: null } property, Receiver: var receiver }:
                        return ReadMember(member, property, receiver);
                    case ValueMemberMeaning { Receiver: var owner }:
                        if (!MayBeHidden(member, owner, context))
                            ReportNotAVariable(operand, "a property");
                        break;
                    case (NamedType or NamespaceMeaning) and var meaning:
                        ReportNotAValue(meaning, operand, context);
                        break;
                    case { } method:
                        return ReadMemberAfterDot(member, method, context);
                }

                return new BoundErrorExpression(operand);
            case IndexExpression { IsSafeNavigation: false } index:
                switch (ResolveSubscript(index, context))
                {
                    case ElementTarget { Array: var array, Index: var position }:
                        return new BoundElementExpression(index, array, position);
                    case IndexerTarget { Property.Getter.Method.Obstacle: null } indexer:
                        return ReadIndexer(index, indexer);
                    case not null:
                        ReportNotAVariable(operand, "a subscript");
                        break;
                }

                return new BoundErrorExpression(operand);
            // What a call returns is no variable, whether it may be null or not.
            case CallExpression call:
                return BindCallExpression(call, context);
            default:
                // A call can change the variable itself, which is of its declared type.
                return WithoutSmartCast(BindExpression(operand, context));
        }
    }

    /// <summary>
    /// Checks that <paramref name="argument"/>, marked with <c>&amp;</c>, passes a variable that
    /// <paramref name="parameter"/> of <paramref name="function"/> accepts, or reports why not.
    /// Flow analysis checks which locals are assigned before the call.
    /// </summary>
    /// <param name="argument">The argument.</param>
    /// <param name="ampersand">Its <c>&amp;</c>.</param>
    /// <param name="variable">What follows <c>&amp;</c>, a result of <see cref="BindReferenceOperand"/>.</param>
    /// <param name="parameter">The parameter that the argument fills.</param>
    /// <param name="function">The function that is called.</param>
    /// <param name="namedBy">The declaration of it whose parameter names the arguments use.</param>
    /// <param name="context">The context at the call.</param>
    /// <returns><paramref name="variable"/>, or an erroneous expression after reporting it.</returns>
    private BoundExpression BindReferenceArgument(
        Argument argument,
        Token ampersand,
        BoundExpression variable,
        ParameterSymbol parameter,
        FunctionSymbol function,
        FunctionSymbol namedBy,
        BindingContext context)
    {
        var name = namedBy.Parameters[parameter.Ordinal].Name;
        var operand = argument.Expression;
        var error = new BoundErrorExpression(operand);
        if (variable.Type == TypeSymbol.Error)
            return error;

        if (!parameter.TakesVariable)
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ArgumentIsNotAReference, ampersand.Span, name, namedBy.DisplayName);
            return error;
        }

        if (DescribeNonVariable(operand, variable, context) is { } description)
        {
            if (!MayBeHidden(operand, (variable as BoundCallExpression)?.Receiver, context))
                ReportNotAVariable(operand, description);
            return error;
        }

        if (FindMismatch(variable, parameter) is { } mismatch)
        {
            var typeNames = new TypeNames([mismatch, .. TypesIn(namedBy)]);
            ImmutableArray<DiagnosticNote> notes = variable.Type.WithoutNulls != parameter.Type.WithoutNulls ? NotesOnReferenceType(variable, parameter.Type)
                : parameter.IsUnannotated ? [NoteOnUnannotated(operand, function.DisplayName)]
                : mismatch == variable.Type ? NotesOnUnannotated(variable)
                : [];
            _diagnostics.Report(DiagnosticDescriptors.Binder.ReferenceTypeMismatch, operand.Span,
                notes,
                name, NameOf(namedBy, typeNames), typeNames.Of(parameter.Type), typeNames.Of(mismatch));
            return error;
        }

        return CheckCanReference(operand, variable, parameter, context) ? variable : error;
    }

    /// <summary>
    /// Checks that a call may change <paramref name="variable"/>, whose type is that of
    /// <paramref name="parameter"/>, or reports why not.
    /// </summary>
    private bool CheckCanReference(Expression operand, BoundExpression variable, ParameterSymbol parameter, BindingContext context) => (operand, variable) switch
    {
        // Whether a 'let' is assigned already is a question of flow.
        (_, BoundVariableExpression { Variable: { IsLoopVariable: false, IsCatchVariable: false } }) when parameter.IsOut => true,
        (_, BoundParameterExpression { Parameter.IsRef: true }) => true,
        (IdentifierExpression identifier, _) => BindNameTarget(identifier, context, isRead: true) is not null,
        (MemberAccessExpression member, BoundFieldExpression { Field: MetadataField field, Receiver: var receiver })
            => UseName(member, receiver, context, () => CheckCanAssign(member.MemberName.Span, member, field, receiver, isRead: true, context)),
        _ => true,
    };

    /// <summary>
    /// Gets the end of the error that <paramref name="argument"/>, a value, is given for <paramref name="parameter"/>, which takes a variable:
    /// how to pass one, if there is a way.
    /// </summary>
    private string AdviceOnReference(Expression argument, ParameterSymbol parameter, BindingContext context)
    {
        if (argument is IdentifierExpression or MemberAccessExpression or IndexExpression)
        {
            if (_body.Try(() => BindReferenceOperand(argument, context) is { Type: var type } variable
                && type != TypeSymbol.Error && variable is not BoundVariableExpression { Variable: { IsMutable: false, HasInitializer: true } }
                && DescribeNonVariable(argument, variable, context) is null && FindMismatch(variable, parameter) is null && CheckCanReference(argument, variable, parameter, context)) is { Value: true, Diagnostics.HasErrors: false })
            {
                return "; write '&' before the argument";
            }

            if (context.CanDeclareLocal && CanRepeat(argument) && argument is not (MemberAccessExpression { IsSafeNavigation: true } or IndexExpression { IsSafeNavigation: true })
                && _body.Try(() => BindAssignmentTarget(argument, argument.Span, context, isRead: false) is (MemberTarget or IndexerTarget) and var target
                    && IsExactType(target.ReadType, parameter.Type)) is { Value: true, Diagnostics.HasErrors: false })
            {
                return parameter.IsOut ? $"; pass a variable with '&' and assign that to '{TextOf(argument)}'"
                    : $"; copy '{TextOf(argument)}' into a 'var', pass that with '&' and assign it back";
            }
        }

        return context.CanDeclareLocal ? "; pass a variable with '&'" : "";
    }

    /// <summary>
    /// Describes <paramref name="operand"/> if it is no variable, or returns <see langword="null"/> if it is one.
    /// </summary>
    /// <param name="operand">What follows <c>&amp;</c>.</param>
    /// <param name="bound">The operand once it is bound.</param>
    /// <param name="context">The context of the operand.</param>
    private string? DescribeNonVariable(Expression operand, BoundExpression bound, BindingContext context) => operand switch
    {
        IdentifierExpression identifier => LookUpValue(identifier, context) switch
        {
            MemberLookup.Found { Member: BackingFieldSymbol } => "a backing field",
            MemberLookup.Found { Member: ValueMemberSymbol and not IFieldSymbol } => "a property",
            _ => null,
        },
        MemberAccessExpression { IsSafeNavigation: true } or IndexExpression { IsSafeNavigation: true } => "a safe call",
        MemberAccessExpression => bound is BoundFieldExpression ? null : "a property",
        IndexExpression => bound is BoundElementExpression ? null : "a subscript",
        CallExpression => "the result of a call",
        LiteralExpression => "a literal",
        ParenthesizedExpression => "an expression in parentheses",
        _ => "an expression",
    };

    private void ReportNotAVariable(Expression operand, string description)
        => _diagnostics.Report(DiagnosticDescriptors.Binder.ReferenceNeedsVariable, operand.Span, description);

    /// <summary>
    /// Finds the type of <paramref name="variable"/> that keeps it from being passed for <paramref name="parameter"/>, a
    /// <c>ref</c> or <c>out</c> one, or returns <see langword="null"/> if it can be. It is the only type that the variable has,
    /// unless it is a .NET field of which only what is read or only what is assigned may be null. One of the two then has to be
    /// that of the parameter, and no null may get where the other has none.
    /// </summary>
    private static TypeSymbol? FindMismatch(BoundExpression variable, ParameterSymbol parameter)
    {
        if (variable is not BoundFieldExpression { Field: MetadataField { AssignedType: var assigned } }
            || assigned == variable.Type
            || parameter.Type != assigned && parameter.Type != variable.Type)
        {
            return IsExactType(variable.Type, parameter.Type) ? null : variable.Type;
        }

        return parameter.Type is NullableTypeSymbol && assigned is not NullableTypeSymbol ? assigned
            : parameter.IsRef && variable.Type is NullableTypeSymbol && parameter.Type is not NullableTypeSymbol ? variable.Type
            : null;
    }

    /// <summary>
    /// Gets whether a variable of type <paramref name="variable"/> can be passed for a <c>ref</c> or
    /// <c>out</c> parameter of type <paramref name="parameter"/>: no conversion applies.
    /// A type that failed to bind matches every type.
    /// </summary>
    private static bool IsExactType(TypeSymbol variable, TypeSymbol parameter)
        => variable == parameter || variable == TypeSymbol.Error || parameter == TypeSymbol.Error;
}
