using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Operators that the <see cref="OperatorTable"/> does not have: whether a .NET type defines
/// them, so that they are not yet supported, or nothing does, so that they are wrong.
/// </summary>
internal sealed partial class Binder
{
    private const string DotNetOperator = "An operator of a .NET type";
    private const string NativeIntegerOperator = "An operator on 'NInt' or 'NUInt'";

    /// <summary>
    /// Reports that unary operator <paramref name="kind"/> cannot be applied to a value of
    /// <paramref name="type"/>, which the operator table has none for, with <paramref name="notesOnNull"/> if it has one for the
    /// type without its <c>?</c>, and with <paramref name="otherNotes"/> if not. A struct that declares operators may have it, and
    /// they have been reported.
    /// </summary>
    private void ReportUnaryOperator(
        UnaryOperatorKind kind, TextSpan operatorSpan, TypeSymbol type, ImmutableArray<DiagnosticNote> notesOnNull, ImmutableArray<DiagnosticNote> otherNotes)
    {
        if (MayHaveOperators(type))
            return;

        if (IsNativeInteger(type) && kind != UnaryOperatorKind.Not)
        {
            ReportUnsupported(operatorSpan, NativeIntegerOperator);
        }
        // An operator with one operand takes the type that defines it.
        else if (OperatorMethods(type).Any(method => method.Name == MethodName(kind) || method.Name == AssignmentMethodName(kind)))
        {
            ReportUnsupported(operatorSpan, DotNetOperator);
        }
        else if (MetadataTypeSymbol.PartOf(type) is { LookupLevels.Missing: { Assembly: not null } missing })
        {
            ReportMissingType(operatorSpan, missing);
        }
        else
        {
            var notes = OperatorTable.LookupUnary(kind, type.NonNullable) is null ? otherNotes : notesOnNull;
            _diagnostics.Report(DiagnosticDescriptors.Binder.UndefinedUnaryOperator, operatorSpan, notes, UnaryOperatorTable.ByKind[kind].Spelling, type.Name);
        }
    }

    /// <summary>
    /// Reports that arithmetic or an ordering is not yet supported because a .NET type defines it
    /// for these operands, or that this depends on a type that is not referenced.
    /// </summary>
    /// <param name="kind">The operator.</param>
    /// <param name="operatorSpan">Where it is.</param>
    /// <param name="left">The left operand, a value.</param>
    /// <param name="right">The right operand, a value.</param>
    /// <param name="isAssignment">Whether this is a compound assignment, which a type can define on its own.</param>
    /// <returns>Whether that is so; otherwise nothing is reported, and the operator is not defined.</returns>
    private bool ReportDotNetOperator(BinaryOperatorKind kind, TextSpan operatorSpan, BoundExpression left, BoundExpression right, bool isAssignment)
    {
        if (MethodName(kind) is not { } name)
            return false;

        var isOrdering = IsOrdering(kind);
        if (OperatorMethods(left.Type).Concat(OperatorMethods(right.Type)).Any(IsDefinedBy)
            || (isAssignment && OperatorMethods(left.Type).Any(IsAssignmentDefinedBy))
            || (isOrdering && IsComparable(left.Type, right)))
        {
            ReportUnsupported(operatorSpan, DotNetOperator);
            return true;
        }

        // The operator may be one of a base type, or the order that of an interface.
        var missing = MetadataTypeSymbol.PartOf(left.Type)?.LookupLevels.Missing
            ?? MetadataTypeSymbol.PartOf(right.Type)?.LookupLevels.Missing
            ?? (isOrdering ? MetadataTypeSymbol.PartOf(left.Type)?.Supertypes.Missing : null);
        if (missing is not { Assembly: not null })
            return false;

        ReportMissingType(operatorSpan, missing);
        return true;

        bool IsDefinedBy(MetadataMethod method)
            => method is { IsStatic: true, ParameterTypes: [var first, var second] }
                && method.Name == name
                && Accepts(method.DeclaringType, first, left)
                && Accepts(method.DeclaringType, second, right);

        bool IsAssignmentDefinedBy(MetadataMethod method)
            => method is { IsStatic: false, ParameterTypes: [var operand] }
                && method.Name == AssignmentMethodName(kind)
                && Accepts(method.DeclaringType, operand, right);
    }

    /// <summary>
    /// Gets the public operators that <paramref name="type"/>, or a type it derives from, defines.
    /// Those that only a type parameter can be used to call are not among them, and neither are
    /// those of the primitive types, which are in the operator table.
    /// </summary>
    private static IEnumerable<MetadataMethod> OperatorMethods(TypeSymbol type)
        => MetadataTypeSymbol.PartOf(type) is { } definition
            ? definition.LookupLevels.Types
                .SelectMany(static level => level)
                .SelectMany(static declaring => declaring.Methods)
                .Where(static method => method.IsSpecialName
                    && method.Name.StartsWith("op_", StringComparison.Ordinal)
                    && !(method.IsStatic && method.IsVirtual))
            : [];

    /// <summary>
    /// Gets whether <paramref name="left"/> is a .NET type that implements <c>IComparable&lt;T&gt;</c>
    /// for a type that <paramref name="right"/> converts to, which orders the two.
    /// </summary>
    private bool IsComparable(TypeSymbol left, BoundExpression right)
        => MetadataTypeSymbol.PartOf(left) is { } definition
            && definition.Supertypes.Types.Any(declaring => declaring.ComparedTypes.Any(compared => Accepts(declaring, compared, right)));

    /// <summary>
    /// Gets whether a parameter of type <paramref name="parameter"/>, in a member of
    /// <paramref name="declaring"/>, accepts <paramref name="operand"/>. In a generic type, a
    /// parameter that no program can write yet is taken for one of the type itself, which most are,
    /// and one whose type is a type parameter accepts anything, since type arguments are not known yet.
    /// </summary>
    private bool Accepts(MetadataTypeSymbol declaring, TypeSymbol parameter, BoundExpression operand)
        => CanConvert(operand, parameter)
            || (parameter == SignatureType.Unrepresentable && declaring.Arity > 0 && _core.IsSubtype(operand.Type, declaring));

    /// <summary>
    /// Gets the name of the .NET method that defines unary operator <paramref name="kind"/>,
    /// or <see langword="null"/> if none does.
    /// </summary>
    private static string? MethodName(UnaryOperatorKind kind) => kind switch
    {
        UnaryOperatorKind.Plus => "op_UnaryPlus",
        UnaryOperatorKind.Minus => "op_UnaryNegation",
        UnaryOperatorKind.Not => "op_LogicalNot",
        UnaryOperatorKind.PrefixIncrement or UnaryOperatorKind.PostfixIncrement => "op_Increment",
        UnaryOperatorKind.PrefixDecrement or UnaryOperatorKind.PostfixDecrement => "op_Decrement",
        _ => null,
    };

    /// <summary>
    /// Gets the name of the .NET method that defines binary operator <paramref name="kind"/>,
    /// or <see langword="null"/> if none does. Equality is not among them, because
    /// it calls <c>Equals</c>.
    /// </summary>
    private static string? MethodName(BinaryOperatorKind kind) => kind switch
    {
        BinaryOperatorKind.Add => "op_Addition",
        BinaryOperatorKind.Subtract => "op_Subtraction",
        BinaryOperatorKind.Multiply => "op_Multiply",
        BinaryOperatorKind.Divide => "op_Division",
        BinaryOperatorKind.Modulo => "op_Modulus",
        BinaryOperatorKind.LessThan => "op_LessThan",
        BinaryOperatorKind.LessThanOrEqual => "op_LessThanOrEqual",
        BinaryOperatorKind.GreaterThan => "op_GreaterThan",
        BinaryOperatorKind.GreaterThanOrEqual => "op_GreaterThanOrEqual",
        _ => null,
    };

    /// <summary>
    /// Gets the name of the instance method that defines <c>++</c> or <c>--</c> as one that
    /// changes its object, or <see langword="null"/> for another operator.
    /// </summary>
    private static string? AssignmentMethodName(UnaryOperatorKind kind) => kind switch
    {
        UnaryOperatorKind.PrefixIncrement or UnaryOperatorKind.PostfixIncrement => "op_IncrementAssignment",
        UnaryOperatorKind.PrefixDecrement or UnaryOperatorKind.PostfixDecrement => "op_DecrementAssignment",
        _ => null,
    };

    /// <summary>
    /// Gets the name of the instance method that defines the compound assignment of
    /// <paramref name="kind"/>, such as <c>+=</c>, or <see langword="null"/> if it has none.
    /// </summary>
    private static string? AssignmentMethodName(BinaryOperatorKind kind) => kind switch
    {
        BinaryOperatorKind.Add => "op_AdditionAssignment",
        BinaryOperatorKind.Subtract => "op_SubtractionAssignment",
        BinaryOperatorKind.Multiply => "op_MultiplicationAssignment",
        BinaryOperatorKind.Divide => "op_DivisionAssignment",
        BinaryOperatorKind.Modulo => "op_ModulusAssignment",
        _ => null,
    };

    /// <summary>
    /// Gets whether <paramref name="kind"/> is arithmetic or an ordering of numbers of which at
    /// least one is a native-sized integer.
    /// </summary>
    private static bool IsArithmeticOnNativeIntegers(BinaryOperatorKind kind, TypeSymbol left, TypeSymbol right)
        => (IsNativeInteger(left) || IsNativeInteger(right))
            && (left.IsNumeric || IsNativeInteger(left))
            && (right.IsNumeric || IsNativeInteger(right))
            && MethodName(kind) is not null;

    private static bool IsOrdering(BinaryOperatorKind kind)
        => kind is BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual
            or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual;

    private static bool IsNativeInteger(TypeSymbol type) => type == TypeSymbol.NInt || type == TypeSymbol.NUInt;

    /// <summary>
    /// Gets whether <paramref name="type"/> is a type of the program that declares or inherits an
    /// <c>operator</c> method, or a class or interface that may inherit one that is not known. The method, or the type that it
    /// would come from, has been reported.
    /// </summary>
    private bool MayHaveOperators(TypeSymbol type)
        => type is DeclaredTypeSymbol declared
            && (type is not StructSymbol && declared.HasUnknownSupertypes
                || _types.SelfAndSupertypesOf(declared)
                    .SelectMany(static declaring => declaring.Declaration.Members)
                    .OfType<FunctionDeclaration>()
                    .Any(static method => method.Modifiers.Any(static modifier => modifier.Kind == ModifierKind.Operator)));
}
