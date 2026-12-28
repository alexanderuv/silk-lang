using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Implicit conversions: where a value of one type is used as another (locals,
/// assignments, arguments, returns). The operand conversions of operators belong
/// to the <see cref="OperatorTable"/>.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Converts <paramref name="expression"/> to <paramref name="targetType"/> if an
    /// implicit conversion exists, and otherwise reports why not and returns an
    /// error expression. Error-typed operands are passed through silently because
    /// their cause has already been reported.
    /// </summary>
    /// <param name="expression">The bound value being used.</param>
    /// <param name="targetType">The type the context expects.</param>
    /// <param name="reportTypeMismatch">
    /// Reports a mismatch between unrelated types; defaults to <see cref="DiagnosticDescriptors.Binder.TypeMismatch"/>.
    /// </param>
    private BoundExpression BindConversion(BoundExpression expression, TypeSymbol targetType, Action? reportTypeMismatch = null)
    {
        var count = _diagnostics.Count;
        expression = ReadThatNeverConverts(expression, targetType);
        var converted = BindConversionCore(expression, targetType, reportTypeMismatch);
        NoteUnusedTest(count, expression, value => CanConvert(value, targetType));
        return converted;
    }

    /// <summary>
    /// Gets the <see cref="BoundErrorExpression.UntestedRead"/> of <paramref name="value"/> if that would not convert to
    /// <paramref name="targetType"/> if it were not null either, so that the error is reported, or else <paramref name="value"/> itself.
    /// </summary>
    private BoundExpression ReadThatNeverConverts(BoundExpression value, TypeSymbol targetType)
        => value is BoundErrorExpression { UntestedRead: { } read } && !CanConvert(read, MadeNullable(targetType)) ? read : value;

    /// <summary>
    /// Does what <see cref="BindConversion(BoundExpression, TypeSymbol, Action?)"/> does, without the note of an <see cref="UnusedTest"/>.
    /// </summary>
    private BoundExpression BindConversionCore(BoundExpression expression, TypeSymbol targetType, Action? reportTypeMismatch)
    {
        var type = expression.Type;
        if (type == TypeSymbol.Error || targetType == TypeSymbol.Error || type == targetType)
            return expression;

        // An expression that never completes stands in for a value of any type.
        if (type == TypeSymbol.Nothing)
            return expression;

        if (type == TypeSymbol.Null)
            return BindNullConversion(expression, targetType);

        if (!CheckHasValue(expression))
            return new BoundErrorExpression(expression.Syntax);

        // Whether a number fits a nullable type depends on the type without its '?'.
        var target = targetType.NonNullable;
        if (expression is BoundLiteralExpression { AdaptsToTargetType: true } literal)
        {
            var value = literal.Value.Int64Value;
            if (target.IsInteger)
            {
                if (target.CanRepresent(value))
                    return Adapt();

                _diagnostics.Report(DiagnosticDescriptors.Binder.IntegerLiteralOutOfRange, literal.Syntax.Span, value, targetType.Name);
                return new BoundErrorExpression(literal.Syntax);
            }

            if (target.NumericKind == NumericKind.FloatingPoint && Conversions.IsExactlyRepresentable(value, target))
                return Adapt();

            BoundExpression Adapt()
                => literal.AdaptTo(target) is var adapted && targetType == target ? adapted : new BoundConversionExpression(adapted, targetType);
        }

        if (AsConvertible(expression, targetType) is var converting && IsImplicitConversion(converting.Type, targetType))
            return converting.Type == targetType ? converting : new BoundConversionExpression(converting, targetType);

        // The conversion of a value that may be null is one that skips null, but it cannot give a type without '?'.
        if (type.NonNullable.IsNumeric && target.IsNumeric && (type.IsNumeric || targetType is NullableTypeSymbol))
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitConversionRequired, expression.Syntax!.Span,
                type.Name, targetType.Name, Conversions.WhyNotImplicit(type.NonNullable, target), AdviceOnConversion(expression, target));
        }
        else if ((type is not NullableTypeSymbol || targetType is NullableTypeSymbol) && _core.FindMissingSupertype(type.NonNullable, targetType.NonNullable) is { } missing)
        {
            // Only a conversion to one known type says so. Where no overload fits, or branches have
            // no common type, the types that were tried are reported instead.
            ReportMissingType(expression.Syntax!.Span, missing);
        }
        else if (reportTypeMismatch is not null)
        {
            reportTypeMismatch();
        }
        else
        {
            var (from, to) = TypeNames.Of(type, targetType);
            _diagnostics.Report(DiagnosticDescriptors.Binder.TypeMismatch, expression.Syntax!.Span, NotesOnMismatch(expression, from, targetType), from, to);
        }

        return new BoundErrorExpression(expression.Syntax);
    }

    /// <summary>
    /// Checks that <paramref name="number"/>, which is converted explicitly, is not a literal
    /// whose value without its fraction does not fit <paramref name="target"/>, an integer type,
    /// or reports it (rule 3.8.3). Any other number converts, whatever its value.
    /// </summary>
    private bool CheckLiteralFits(BoundExpression number, TypeSymbol target)
    {
        if (LiteralFits(number, target))
            return true;

        _diagnostics.Report(DiagnosticDescriptors.Binder.ValueDoesNotFit, number.Syntax!.Span, LiteralValueOf(number)!, target.Name);
        return false;
    }

    /// <summary>
    /// Gets whether <paramref name="number"/> is no literal whose value without its fraction does not fit <paramref name="target"/>, an
    /// integer type.
    /// </summary>
    private static bool LiteralFits(BoundExpression number, TypeSymbol target)
        => !target.IsInteger || LiteralValueOf(number) is not { } value || target.CanRepresent(value.IntegerPart);

    /// <summary>
    /// Gets the value of a numeric literal with any signs before it, or <see langword="null"/>
    /// if <paramref name="number"/> is another expression.
    /// </summary>
    private static ConstantValue? LiteralValueOf(BoundExpression number) => number switch
    {
        BoundLiteralExpression literal => literal.Value,
        BoundUnaryExpression { Operator.Kind: BoundUnaryOperatorKind.Identity } plus => LiteralValueOf(plus.Operand),
        BoundUnaryExpression { Operator.Kind: BoundUnaryOperatorKind.Negation } minus => LiteralValueOf(minus.Operand)?.Negate(),
        _ => null,
    };

    /// <summary>
    /// Gets whether every value of type <paramref name="from"/> converts implicitly to
    /// <paramref name="to"/>: by a conversion between built-in types, or because
    /// <paramref name="to"/> is <c>Any</c>, a base class or an interface of <paramref name="from"/>.
    /// <paramref name="to"/> may also be a supertype that is not known (see <see cref="MayDeriveFrom"/>).
    /// To a nullable type, what converts without the <c>?</c> of both converts too (rule 3.8.1), and a nullable type converts
    /// to no other (rule 3.7).
    /// </summary>
    private bool IsImplicitConversion(TypeSymbol from, TypeSymbol to)
        => to is NullableTypeSymbol { UnderlyingType: var underlying } ? IsImplicitConversion(from.NonNullable, underlying)
            : from is not NullableTypeSymbol && IsImplicitToNonNullable(from, to);

    private bool IsImplicitToNonNullable(TypeSymbol from, TypeSymbol to)
        => Conversions.IsImplicit(from, to)
            || _core.IsSubtype(from, to)
            || MayDeriveFrom(from, to);

    /// <summary>
    /// Gets whether <paramref name="type"/> is a type of the program with supertypes that have been reported and
    /// are not known, and <paramref name="supertype"/> may be one of them: an interface, for a class another
    /// class, or a type that was listed although it cannot be a supertype.
    /// </summary>
    private bool MayDeriveFrom(TypeSymbol type, TypeSymbol supertype)
        => supertype is NullableTypeSymbol { UnderlyingType: var underlying } ? MayDeriveFrom(type.NonNullable, underlying)
            : type is DeclaredTypeSymbol { HasUnknownSupertypes: true } declared
            && (supertype.IsInterface
                || type is ClassSymbol && supertype is ClassSymbol or MetadataTypeSymbol { IsValueType: false }
                // It has 'Any' in any case.
                || supertype != TypeSymbol.Any && SelfAndSupertypesOf(declared).Any(inheriting
                    => _rejectedSupertypes.GetValueOrDefault(inheriting)?.Exists(rejected => _core.IsSubtype(rejected, supertype)) is true));

    /// <summary>
    /// Gets whether an object may have both of two types although <see cref="OperatorTable.CanBeOneObject"/> finds none that has,
    /// because of a header that has been reported: one may be a supertype of the other (see <see cref="MayDeriveFrom"/>), or one
    /// is an interface and the other is a type that a header lists although it cannot, such as a class that is not <c>open</c>.
    /// </summary>
    private bool MayBeOneObject(TypeSymbol left, TypeSymbol right)
    {
        return MayDeriveFrom(left, right)
            || MayDeriveFrom(right, left)
            || left.IsInterface && IsRejectedSupertype(right)
            || right.IsInterface && IsRejectedSupertype(left);

        bool IsRejectedSupertype(TypeSymbol type) => _rejectedSupertypes.Values.Any(rejected => rejected.Contains(type));
    }

    /// <summary>
    /// Gets whether <paramref name="expression"/> converts implicitly to
    /// <paramref name="targetType"/>, by the rules of <see cref="BindConversion(BoundExpression, TypeSymbol, Action?)"/>,
    /// without reporting anything.
    /// </summary>
    private bool CanConvert(BoundExpression expression, TypeSymbol targetType)
    {
        var type = expression.Type;
        if (type == targetType || type == TypeSymbol.Nothing || type == TypeSymbol.Error || targetType == TypeSymbol.Error)
            return true;

        switch (expression)
        {
            case BoundLiteralExpression { AdaptsToTargetType: true } literal:
                var value = literal.Value.Int64Value;
                var target = targetType.NonNullable;
                if (target.IsInteger)
                    return target.CanRepresent(value);
                if (target.NumericKind == NumericKind.FloatingPoint && Conversions.IsExactlyRepresentable(value, target))
                    return true;
                break;
        }

        return type.HasValue && IsImplicitConversion(AsConvertible(expression, targetType).Type, targetType);
    }

    /// <summary>
    /// Binds an integer literal written without a suffix: <c>Int</c> if the value fits,
    /// otherwise <c>Long</c> (rule 5.1). Its type can still adapt to its context.
    /// </summary>
    private static BoundLiteralExpression UnsuffixedIntegerLiteral(SyntaxNode syntax, long value)
        => TypeSymbol.Int.CanRepresent(value)
            ? new BoundLiteralExpression(syntax, ConstantValue.Create((int)value), adaptsToTargetType: true)
            : new BoundLiteralExpression(syntax, ConstantValue.Create(value), adaptsToTargetType: true);
}
