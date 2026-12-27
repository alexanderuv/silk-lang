using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Arguments marked with <c>&amp;</c>, which pass a variable to a <c>ref</c> or <c>out</c>
/// parameter (rules 4.19.1 to 4.19.3). A field of a struct that a property holds is one of a copy,
/// which the lowerer stores back after the call (rule 4.4.2).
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
                        if (!MayUseUnknownMember(member, owner, context))
                            ReportNotAVariable(operand, "a property");
                        break;
                    case (NamedType or NamespaceMeaning) and var meaning:
                        ReportNotAValue(meaning, operand, context);
                        break;
                    case { } method:
                        return ReadMemberAfterDot(member, method, context, ExpressionUse.Value);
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
                return BindCallExpression(call, context, ExpressionUse.Value);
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
            if (!MayUseUnknownMember(operand, (variable as BoundCallExpression)?.Receiver, context))
                ReportNotAVariable(operand, description);
            return error;
        }

        if (!IsExactType(variable.Type, parameter.Type))
        {
            if (variable.Type is NullableTypeSymbol { UnderlyingType: { IsValueType: false } underlying } && IsExactType(underlying, parameter.Type))
            {
                ReportNullForDotNet(operand);
                return error;
            }

            var typeNames = new TypeNames([variable.Type, .. TypesIn(namedBy)]);
            _diagnostics.Report(DiagnosticDescriptors.Binder.ReferenceTypeMismatch, operand.Span,
                name, NameOf(namedBy, typeNames), typeNames.Of(parameter.Type), typeNames.Of(variable.Type));
            return error;
        }

        if (!CheckCanReference(operand, variable, parameter, context))
            return error;

        if (function is MetadataMethod method && method.MayAssignNull(parameter))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.VariableMayBecomeNull, TextSpan.FromBounds(ampersand.Span.Start, operand.Span.End),
                NameOfVariable(variable), name, namedBy.DisplayName);
            return error;
        }

        return variable;
    }

    /// <summary>
    /// Checks that a call may change <paramref name="variable"/>, whose type is that of
    /// <paramref name="parameter"/>, or reports why not (rules 4.19.1 and 4.19.2).
    /// </summary>
    private bool CheckCanReference(Expression operand, BoundExpression variable, ParameterSymbol parameter, BindingContext context) => (operand, variable) switch
    {
        // Whether a 'let' is assigned already is a question of flow.
        (_, BoundVariableExpression { Variable.IsLoopVariable: false }) when parameter.IsOut => true,
        (_, BoundParameterExpression { Parameter.IsRef: true }) => true,
        (IdentifierExpression identifier, _) => BindNameTarget(identifier, context, isRead: true) is not null,
        (MemberAccessExpression member, BoundFieldExpression { Field: MetadataField field, Receiver: var receiver })
            => CheckCanAssign(member, field, receiver, isRead: true, context),
        _ => CheckNotNull(variable, ExpressionUse.Value) is not BoundErrorExpression,
    };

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
            BackingFieldSymbol => "a backing field",
            PropertySymbol or MetadataProperty => "a property",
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
    /// Gets the name of <paramref name="variable"/> in a message.
    /// </summary>
    private static string NameOfVariable(BoundExpression variable) => variable switch
    {
        BoundVariableExpression { Variable.Name: var name } => name,
        BoundParameterExpression { Parameter.Name: var name } => name,
        BoundFieldExpression { Field: MetadataField field } => $"{field.DeclaringType.SilkName}.{field.Name}",
        BoundElementExpression { Array.Type.Name: var array } => $"{array}.{MetadataIndexer.SilkName}",
        _ => throw new UnreachableException($"'{variable.GetType().Name}' is not a variable."),
    };

    /// <summary>
    /// Gets whether a variable of type <paramref name="variable"/> can be passed for a <c>ref</c> or
    /// <c>out</c> parameter of type <paramref name="parameter"/>: no conversion applies, but an array
    /// that says nothing about null for its elements matches either (rule 10.1.3). A type that
    /// failed to bind matches every type.
    /// </summary>
    private static bool IsExactType(TypeSymbol variable, TypeSymbol parameter)
        => variable == parameter
            || variable == TypeSymbol.Error
            || parameter == TypeSymbol.Error
            || variable is ArrayTypeSymbol array && parameter is ArrayTypeSymbol other && array.Accepts(other) && other.Accepts(array);
}
