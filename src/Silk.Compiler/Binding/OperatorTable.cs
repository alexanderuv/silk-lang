using System.Collections.Frozen;
using System.Diagnostics;
using System.Reflection.Metadata;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The result of applying a binary operator to two bound operands: the bound
/// operator expression, or <see langword="null"/> when the operator is not defined
/// for the operands.
/// </summary>
/// <param name="Expression">The operator applied to its converted operands, or <see langword="null"/>.</param>
/// <param name="WhyNoCommonType">
/// When <paramref name="Expression"/> is <see langword="null"/> but the operator is defined
/// for each operand's own type, so the mix of types is the problem rather than the
/// operator: why the operand types have no common type. Otherwise <see langword="null"/>.
/// </param>
internal readonly record struct BinaryOperatorApplication(BoundBinaryExpression? Expression, string? WhyNoCommonType);

/// <summary>
/// The operator module: which operators exist for which operand types, how their
/// operands are converted (including the promotion of 8- and 16-bit integers to
/// <c>Int</c>), what they produce, and the IL they emit.
/// </summary>
/// <remarks>
/// The binder and the lowerer build every operator through this module, and the
/// emitter only reads the <see cref="OperatorIL"/> of the operator it resolved.
/// Adding an operator or a type means adding entries here. Only equality is also defined for
/// types that are not in the table, and for values that may be null, by <see cref="ApplyAnyEquality"/>.
/// </remarks>
internal static class OperatorTable
{
    // Declared before the tables, which are built from them.
    private static readonly OperatorIL EqualInstruction = new() { OpCode = ILOpCode.Ceq, BranchWhenTrue = ILOpCode.Beq, BranchWhenFalse = ILOpCode.Bne_un };
    private static readonly OperatorIL NotEqualInstruction = new() { OpCode = ILOpCode.Ceq, NegatesResult = true, BranchWhenTrue = ILOpCode.Bne_un, BranchWhenFalse = ILOpCode.Beq };

    private static readonly FrozenDictionary<(BinaryOperatorKind, TypeSymbol, TypeSymbol), BoundBinaryOperator> BinaryOperators = BuildBinaryOperators();
    private static readonly FrozenDictionary<(UnaryOperatorKind, TypeSymbol), BoundUnaryOperator> UnaryOperators = BuildUnaryOperators();

    /// <summary>
    /// Applies binary operator <paramref name="kind"/> to two bound operands. The
    /// operands are converted, in order:
    /// <list type="number">
    /// <item>an unsuffixed integer literal adopts the other operand's numeric type when it fits exactly;</item>
    /// <item>signed and unsigned integer operands are left as they are: they never mix;</item>
    /// <item>two 8- or 16-bit integer operands (or one and an <c>Int</c> literal) are both promoted to <c>Int</c>;</item>
    /// <item>
    /// otherwise, if one operand's type converts implicitly to the other's, it is widened to it.
    /// A <c>Char</c> is widened to an <c>Int</c> or <c>Long</c> only to compare them: it has no arithmetic.
    /// </item>
    /// </list>
    /// </summary>
    public static BinaryOperatorApplication ApplyBinary(SyntaxNode syntax, BinaryOperatorKind kind, BoundExpression left, BoundExpression right)
    {
        left = AdaptLiteralOperand(left, right.Type);
        right = AdaptLiteralOperand(right, left.Type);

        // A literal that does not fit a narrow operand's type still takes part in
        // narrow arithmetic: `b * 1000` is an Int whatever b's signedness.
        var leftIsNarrow = left.Type.IsNarrowInteger || IsIntLiteralNextToNarrow(left, right);
        var rightIsNarrow = right.Type.IsNarrowInteger || IsIntLiteralNextToNarrow(right, left);
        var (leftType, rightType) = OperandTypes(kind, left.Type, leftIsNarrow, right.Type, rightIsNarrow);

        if (Find(kind, leftType, rightType) is { } op)
            return new(new BoundBinaryExpression(syntax, ConvertTo(left, op.LeftType), op, ConvertTo(right, op.RightType)), null);

        var mixesDefinedTypes = leftType != rightType && leftType.IsNumeric && rightType.IsNumeric &&
            LookupBinary(kind, leftType, leftType) is not null && LookupBinary(kind, rightType, rightType) is not null;
        return new(null, mixesDefinedTypes ? Conversions.WhyNoCommonType(leftType, rightType) : null);
    }

    /// <summary>
    /// Applies <c>==</c>, <c>!=</c>, <c>===</c> or <c>!==</c>, whichever <paramref name="kind"/> is, to two bound operands of any
    /// types. Those that may be null are compared by their types without the <c>?</c>, and null equals only null.
    /// At most one operand is the literal <c>null</c>, and the other one may then be null.
    /// </summary>
    public static BinaryOperatorApplication ApplyAnyEquality(SyntaxNode syntax, BinaryOperatorKind kind, BoundExpression left, BoundExpression right, CoreTypes core)
    {
        if (left.Type == TypeSymbol.Null || right.Type == TypeSymbol.Null)
        {
            var type = (left.Type == TypeSymbol.Null ? right : left).Type.NonNullable;
            return IsReferenceEquality(kind) && !HasReferenceEquality(type) ? default : new(ApplyNullable(left, valueOperator: null, right), null);
        }

        var (leftValue, rightValue) = (WithoutNull(left), WithoutNull(right));
        var (binary, whyNoCommonType) = ApplyBinary(syntax, kind, leftValue, rightValue);
        binary ??= ApplyEquality(syntax, kind, leftValue, rightValue, core);
        if (binary is null || left.Type is not NullableTypeSymbol && right.Type is not NullableTypeSymbol)
            return new(binary, whyNoCommonType);

        // Whatever compares references handles null as well.
        var op = binary.Operator;
        return new(
            op.LeftType.IsValueType
                ? ApplyNullable(left.Type is NullableTypeSymbol ? left : binary.Left, op, right.Type is NullableTypeSymbol ? right : binary.Right)
                : new(syntax, ConvertReference(left, binary.Left), op, ConvertReference(right, binary.Right)),
            null);

        BoundBinaryExpression ApplyNullable(BoundExpression left, BoundBinaryOperator? valueOperator, BoundExpression right)
        {
            var nullableKind = kind is BinaryOperatorKind.Equals or BinaryOperatorKind.ReferenceEquals
                ? BoundBinaryOperatorKind.NullableEqual
                : BoundBinaryOperatorKind.NullableNotEqual;
            return new(
                syntax, left, new(kind, nullableKind, left.Type, right.Type, TypeSymbol.Bool, OperatorIL.None) { ValueOperator = valueOperator }, right);
        }

        // An operand that may be null gets the '?' type of what it was converted to without its '?'.
        static BoundExpression ConvertReference(BoundExpression operand, BoundExpression converted)
            => operand.Type is NullableTypeSymbol ? ConvertTo(operand, new NullableTypeSymbol(converted.Type)) : converted;
    }

    /// <summary>
    /// Gets <paramref name="operand"/> with its type without the <c>?</c>, to find out what applies to the values of that type.
    /// </summary>
    public static BoundExpression WithoutNull(BoundExpression operand)
        => operand.Type is NullableTypeSymbol { UnderlyingType: var underlying } ? new BoundCastExpression(operand.Syntax!, operand, underlying) : operand;

    /// <summary>
    /// Applies <c>==</c>, <c>!=</c>, <c>===</c> or <c>!==</c> to two bound operands whose types
    /// <see cref="ApplyBinary"/> has no operator for, because a .NET type, a struct or a class is among them.
    /// </summary>
    /// <returns>
    /// The comparison, or <see langword="null"/> if <paramref name="kind"/> is another operator,
    /// the types are unrelated, or both operands are arrays, whose contents <c>==</c> compares,
    /// which is not yet supported.
    /// </returns>
    public static BoundBinaryExpression? ApplyEquality(SyntaxNode syntax, BinaryOperatorKind kind, BoundExpression left, BoundExpression right, CoreTypes core)
    {
        switch (kind)
        {
            case BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals:
                if (FindWiderType(left.Type, right.Type, core) is not { } type || type is ArrayTypeSymbol)
                    return null;

                var equals = ValueEquality(kind, type);
                return new(syntax, ConvertTo(left, type), equals, ConvertTo(right, type));

            case BinaryOperatorKind.ReferenceEquals or BinaryOperatorKind.ReferenceNotEquals:
                if (!HasReferenceEquality(left.Type) || !HasReferenceEquality(right.Type) || !CanBeOneObject(left.Type, right.Type, core))
                    return null;

                return CompareReferences(syntax, kind, left, right);

            default:
                return null;
        }
    }

    /// <summary>
    /// Applies <c>===</c> or <c>!==</c>, whichever <paramref name="kind"/> is, to two references, whatever their types.
    /// </summary>
    public static BoundBinaryExpression CompareReferences(SyntaxNode syntax, BinaryOperatorKind kind, BoundExpression left, BoundExpression right)
    {
        var isSame = kind == BinaryOperatorKind.ReferenceEquals;
        return new(syntax, left, new BoundBinaryOperator(
            kind,
            isSame ? BoundBinaryOperatorKind.ReferenceEqual : BoundBinaryOperatorKind.ReferenceNotEqual,
            left.Type,
            right.Type,
            TypeSymbol.Bool,
            isSame ? EqualInstruction : NotEqualInstruction), right);
    }

    /// <summary>
    /// Gets whether <paramref name="kind"/> is <c>===</c> or <c>!==</c>.
    /// </summary>
    public static bool IsReferenceEquality(BinaryOperatorKind kind)
        => kind is BinaryOperatorKind.ReferenceEquals or BinaryOperatorKind.ReferenceNotEquals;

    /// <summary>
    /// Gets whether <c>===</c> applies to values of <paramref name="type"/>: they are references,
    /// and the type says so, which <c>Any</c> does not. Whether two equal strings are one object
    /// is up to .NET, so it does not apply to <c>String</c> either.
    /// </summary>
    public static bool HasReferenceEquality(TypeSymbol type)
        => type is { HasValue: true, IsValueType: false } && type != TypeSymbol.String && type != TypeSymbol.Any;

    /// <summary>
    /// Finds the one of two types that the other is a subtype of, or
    /// <see langword="null"/> if they are unrelated.
    /// </summary>
    private static TypeSymbol? FindWiderType(TypeSymbol left, TypeSymbol right, CoreTypes core)
        => core.IsSubtype(right, left) ? left
            : core.IsSubtype(left, right) ? right
            : null;

    /// <summary>
    /// Makes <c>==</c> or <c>!=</c> for two values of <paramref name="type"/>, by <c>Equals</c>. The
    /// default comparer of the type calls the <c>Equals</c> of <c>IEquatable</c> if the type
    /// implements that for itself, or else the one that takes any object, and handles null. The values of an enum are equal
    /// when their numbers are, so they need no call.
    /// </summary>
    /// <remarks>
    /// <c>Object.Equals(left, right)</c> would not do: it boxes a struct, never uses <c>IEquatable&lt;T&gt;</c>, and does not call
    /// <c>Equals</c> when both operands are the same object.
    /// </remarks>
    private static BoundBinaryOperator ValueEquality(BinaryOperatorKind kind, TypeSymbol type)
    {
        var isEqual = kind == BinaryOperatorKind.Equals;
        return type.IsEnum
            ? new(kind, isEqual ? BoundBinaryOperatorKind.Equal : BoundBinaryOperatorKind.NotEqual, type, type, TypeSymbol.Bool,
                isEqual ? EqualInstruction : NotEqualInstruction)
            : new(kind, isEqual ? BoundBinaryOperatorKind.ObjectEqual : BoundBinaryOperatorKind.ObjectNotEqual, type, type, TypeSymbol.Bool,
                new() { ComparedType = type, NegatesResult = !isEqual });
    }

    /// <summary>
    /// Gets the IL that compares two values of a property of type <paramref name="type"/> for the
    /// generated equality of its struct: that of <c>==</c>, except that <c>Float</c>
    /// and <c>Double</c>, nullable or not, are compared by <c>Equals</c>, so that a <c>NaN</c> equals a <c>NaN</c>.
    /// </summary>
    public static OperatorIL PropertyEquality(TypeSymbol type)
        => type.NonNullable.NumericKind != NumericKind.FloatingPoint && LookupBinary(BinaryOperatorKind.Equals, type, type) is { } equals
            ? equals.IL
            : ValueEquality(BinaryOperatorKind.Equals, type).IL;

    /// <summary>
    /// Gets whether an object can have both of two reference types: one is a subtype of the
    /// other, or one is an interface and a class derived from the other may implement it. .NET
    /// lets an array of a class be one of its base class or interface too.
    /// </summary>
    public static bool CanBeOneObject(TypeSymbol left, TypeSymbol right, CoreTypes core)
    {
        if (left is ArrayTypeSymbol { ElementType: var leftElement } && right is ArrayTypeSymbol { ElementType: var rightElement })
        {
            return leftElement == rightElement
                || (!leftElement.IsValueType && !rightElement.IsValueType && CanBeOneObject(leftElement, rightElement, core));
        }

        return FindWiderType(left, right, core) is not null
            || (left.IsInterface && IsExtensible(right))
            || (right.IsInterface && IsExtensible(left));

        static bool IsExtensible(TypeSymbol type) => type is NamedTypeSymbol { MayBeExtended: true };
    }

    /// <summary>
    /// Applies unary operator <paramref name="kind"/> (<c>+</c>, <c>-</c> or <c>!</c>) to a
    /// bound operand, promoting an 8- or 16-bit integer to <c>Int</c>, or returns
    /// <see langword="null"/> if it is not defined for the operand. <c>++</c> and <c>--</c>
    /// assign their variable, so they are bound as a <see cref="BoundIncrementExpression"/>
    /// instead and throw here.
    /// </summary>
    public static BoundUnaryExpression? ApplyUnary(SyntaxNode syntax, UnaryOperatorKind kind, BoundExpression operand)
    {
        if (IsIncrement(kind))
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Increments are bound as a BoundIncrementExpression.");

        return LookupUnary(kind, operand.Type) is { } op
            ? new BoundUnaryExpression(syntax, op, ConvertTo(operand, op.OperandType))
            : null;
    }

    /// <summary>
    /// Joins two conditions with <c>&amp;&amp;</c> or <c>||</c>. Either may be of type <c>Nothing</c>, because it never completes,
    /// so they are taken as <c>Bool</c>s, unconverted.
    /// </summary>
    public static BoundBinaryExpression JoinConditions(SyntaxNode syntax, BinaryOperatorKind kind, BoundExpression left, BoundExpression right)
        => new(syntax, left, LookupBinary(kind, TypeSymbol.Bool, TypeSymbol.Bool) ?? throw new UnreachableException($"No operator '{kind}' for 'Bool'."), right);

    /// <summary>
    /// Finds binary operator <paramref name="kind"/> for operands of the given types, or
    /// <see langword="null"/> if it is not defined for them. The operator's
    /// <see cref="BoundBinaryOperator.LeftType"/> and <see cref="BoundBinaryOperator.RightType"/>
    /// are the types the operands convert to.
    /// </summary>
    /// <remarks>
    /// Only the types are known here, so the rules about integer literals (step 1 of
    /// <see cref="ApplyBinary"/>, and an <c>Int</c> literal joining narrow arithmetic)
    /// do not apply: bound operands go through <see cref="ApplyBinary"/>.
    /// </remarks>
    public static BoundBinaryOperator? LookupBinary(BinaryOperatorKind kind, TypeSymbol left, TypeSymbol right)
    {
        var (leftType, rightType) = OperandTypes(kind, left, left.IsNarrowInteger, right, right.IsNarrowInteger);
        return Find(kind, leftType, rightType);
    }

    /// <summary>
    /// Finds the operator for operands that already have the types it takes. <c>String + value</c>
    /// is not in the table, because it accepts a value of any type on the right;
    /// <c>value + String</c> is not concatenation.
    /// </summary>
    private static BoundBinaryOperator? Find(BinaryOperatorKind kind, TypeSymbol left, TypeSymbol right)
        => kind == BinaryOperatorKind.Add && left == TypeSymbol.String && right.HasValue
            ? new BoundBinaryOperator(kind, BoundBinaryOperatorKind.StringConcatenation, left, right, TypeSymbol.String, OperatorIL.None)
            : BinaryOperators.GetValueOrDefault((kind, left, right));

    /// <summary>
    /// Finds unary operator <paramref name="kind"/> for an operand of type
    /// <paramref name="operand"/>, or <see langword="null"/> if it is not defined for it.
    /// <c>++</c> and <c>--</c> keep the variable's type; the other operators promote an
    /// 8- or 16-bit integer to <c>Int</c>.
    /// </summary>
    public static BoundUnaryOperator? LookupUnary(UnaryOperatorKind kind, TypeSymbol operand)
    {
        var operandType = IsIncrement(kind) ? operand : Promote(operand);
        return UnaryOperators.GetValueOrDefault((kind, operandType));
    }

    /// <summary>
    /// The promotion of an 8- or 16-bit integer operand to <c>Int</c>.
    /// </summary>
    private static TypeSymbol Promote(TypeSymbol type) => type.IsNarrowInteger ? TypeSymbol.Int : type;

    /// <summary>
    /// The types two operands convert to before operator <paramref name="kind"/> applies (steps 2 to 4 of
    /// <see cref="ApplyBinary"/>). An operand counts as narrow when its type is an 8- or
    /// 16-bit integer, or when it is an <c>Int</c> literal next to one.
    /// </summary>
    private static (TypeSymbol Left, TypeSymbol Right) OperandTypes(
        BinaryOperatorKind kind, TypeSymbol left, bool leftIsNarrow, TypeSymbol right, bool rightIsNarrow)
    {
        var literalJoinsNarrow = leftIsNarrow != left.IsNarrowInteger || rightIsNarrow != right.IsNarrowInteger;
        if (Conversions.IsSignedUnsignedMix(left, right) && !literalJoinsNarrow)
            return (left, right);

        if (leftIsNarrow && rightIsNarrow)
            return (Promote(left), Promote(right));

        if (CanWiden(left) && CanWiden(right) && left != right)
        {
            if (Conversions.IsImplicit(left, right))
                return (right, right);
            if (Conversions.IsImplicit(right, left))
                return (left, left);
        }

        return (left, right);

        bool CanWiden(TypeSymbol type) => type.IsNumeric || (type == TypeSymbol.Char && IsComparison(kind));
    }

    /// <summary>
    /// Whether <paramref name="operand"/> is an unsuffixed <c>Int</c> literal next to an
    /// 8- or 16-bit integer, which it did not fit. It is a constant rather than a signed
    /// value, so it joins the narrow arithmetic instead of counting as a signed operand.
    /// </summary>
    private static bool IsIntLiteralNextToNarrow(BoundExpression operand, BoundExpression other)
        => operand is BoundLiteralExpression { AdaptsToTargetType: true } && operand.Type == TypeSymbol.Int && other.Type.IsNarrowInteger;

    private static BoundExpression AdaptLiteralOperand(BoundExpression operand, TypeSymbol otherType)
    {
        if (operand is not BoundLiteralExpression { AdaptsToTargetType: true } literal || literal.Type == otherType)
            return operand;

        var value = literal.Value.Int64Value;
        var fits = otherType.IsInteger
            ? otherType.CanRepresent(value)
            : otherType.NumericKind == NumericKind.FloatingPoint && Conversions.IsExactlyRepresentable(value, otherType);

        return fits ? literal.AdaptTo(otherType) : operand;
    }

    private static BoundExpression ConvertTo(BoundExpression operand, TypeSymbol type)
        => operand.Type == type ? operand : new BoundConversionExpression(operand, type);

    /// <summary>
    /// Gets whether <paramref name="kind"/> compares the values of its operands, by order or for
    /// equality, which <c>===</c> and <c>!==</c> do not.
    /// </summary>
    private static bool IsComparison(BinaryOperatorKind kind)
        => kind is BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual
            or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual
            or BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals;

    /// <summary>
    /// Gets whether <paramref name="kind"/> is <c>++</c> or <c>--</c>, before or after its operand.
    /// </summary>
    public static bool IsIncrement(UnaryOperatorKind kind)
        => kind is UnaryOperatorKind.PrefixIncrement or UnaryOperatorKind.PostfixIncrement
            or UnaryOperatorKind.PrefixDecrement or UnaryOperatorKind.PostfixDecrement;

    /// <summary>
    /// The types arithmetic is defined over. Narrower integers are promoted to
    /// <c>Int</c> before lookup.
    /// </summary>
    private static IEnumerable<TypeSymbol> ArithmeticTypes
        => TypeSymbol.BuiltInTypes.Where(t => t.IsNumeric && !t.IsNarrowInteger);

    private static FrozenDictionary<(BinaryOperatorKind, TypeSymbol, TypeSymbol), BoundBinaryOperator> BuildBinaryOperators()
    {
        var table = new Dictionary<(BinaryOperatorKind, TypeSymbol, TypeSymbol), BoundBinaryOperator>();

        void Add(BinaryOperatorKind syntaxKind, BoundBinaryOperatorKind kind, TypeSymbol left, TypeSymbol right, TypeSymbol result, OperatorIL il)
            => table.Add((syntaxKind, left, right), new BoundBinaryOperator(syntaxKind, kind, left, right, result, il));

        void AddSame(BinaryOperatorKind syntaxKind, BoundBinaryOperatorKind kind, TypeSymbol type, TypeSymbol result, OperatorIL il)
            => Add(syntaxKind, kind, type, type, result, il);

        // Arithmetic is unchecked: integer overflow wraps around. Unsigned operands use the .un forms.
        foreach (var type in ArithmeticTypes)
        {
            var unsigned = type.NumericKind == NumericKind.UnsignedInteger;
            AddSame(BinaryOperatorKind.Add, BoundBinaryOperatorKind.Addition, type, type, Instruction(ILOpCode.Add));
            AddSame(BinaryOperatorKind.Subtract, BoundBinaryOperatorKind.Subtraction, type, type, Instruction(ILOpCode.Sub));
            AddSame(BinaryOperatorKind.Multiply, BoundBinaryOperatorKind.Multiplication, type, type, Instruction(ILOpCode.Mul));
            var divide = Instruction(unsigned ? ILOpCode.Div_un : ILOpCode.Div);
            var remainder = Instruction(unsigned ? ILOpCode.Rem_un : ILOpCode.Rem);
            AddSame(BinaryOperatorKind.Divide, BoundBinaryOperatorKind.Division, type, type, divide);
            AddSame(BinaryOperatorKind.Modulo, BoundBinaryOperatorKind.Remainder, type, type, remainder);
        }

        // Char is ordered by its UTF-16 code unit but has no arithmetic.
        foreach (var type in ArithmeticTypes.Append(TypeSymbol.Char))
        {
            var unsigned = type.NumericKind == NumericKind.UnsignedInteger;
            var floatingPoint = type.NumericKind == NumericKind.FloatingPoint;

            // A comparison of integers can be a branch. With NaN, a floating-point
            // comparison and its opposite can both be false, so a branch on one can't be
            // negated by flipping it: floating-point comparisons are pushed and tested.
            OperatorIL Comparison(ILOpCode compare, bool negates, ILOpCode whenTrue, ILOpCode whenFalse) => new()
            {
                OpCode = compare,
                NegatesResult = negates,
                BranchWhenTrue = floatingPoint ? null : whenTrue,
                BranchWhenFalse = floatingPoint ? null : whenFalse,
            };

            // Unsigned operands use the .un forms. <= and >= are emitted as "not >" and
            // "not <"; for floating-point operands that is "not (unordered or >)", so that
            // comparisons with NaN are false.
            var (lessThan, greaterThan, lessThanOrEqual, greaterThanOrEqual) = unsigned
                ? (Comparison(ILOpCode.Clt_un, false, ILOpCode.Blt_un, ILOpCode.Bge_un),
                    Comparison(ILOpCode.Cgt_un, false, ILOpCode.Bgt_un, ILOpCode.Ble_un),
                    Comparison(ILOpCode.Cgt_un, true, ILOpCode.Ble_un, ILOpCode.Bgt_un),
                    Comparison(ILOpCode.Clt_un, true, ILOpCode.Bge_un, ILOpCode.Blt_un))
                : (Comparison(ILOpCode.Clt, false, ILOpCode.Blt, ILOpCode.Bge),
                    Comparison(ILOpCode.Cgt, false, ILOpCode.Bgt, ILOpCode.Ble),
                    Comparison(floatingPoint ? ILOpCode.Cgt_un : ILOpCode.Cgt, true, ILOpCode.Ble, ILOpCode.Bgt),
                    Comparison(floatingPoint ? ILOpCode.Clt_un : ILOpCode.Clt, true, ILOpCode.Bge, ILOpCode.Blt));

            AddSame(BinaryOperatorKind.LessThan, BoundBinaryOperatorKind.LessThan, type, TypeSymbol.Bool, lessThan);
            AddSame(BinaryOperatorKind.GreaterThan, BoundBinaryOperatorKind.GreaterThan, type, TypeSymbol.Bool, greaterThan);
            AddSame(BinaryOperatorKind.LessThanOrEqual, BoundBinaryOperatorKind.LessThanOrEqual, type, TypeSymbol.Bool, lessThanOrEqual);
            AddSame(BinaryOperatorKind.GreaterThanOrEqual, BoundBinaryOperatorKind.GreaterThanOrEqual, type, TypeSymbol.Bool, greaterThanOrEqual);
            AddSame(BinaryOperatorKind.Equals, BoundBinaryOperatorKind.Equal, type, TypeSymbol.Bool,
                Comparison(ILOpCode.Ceq, false, ILOpCode.Beq, ILOpCode.Bne_un));
            AddSame(BinaryOperatorKind.NotEquals, BoundBinaryOperatorKind.NotEqual, type, TypeSymbol.Bool,
                Comparison(ILOpCode.Ceq, true, ILOpCode.Bne_un, ILOpCode.Beq));
        }

        // Equality is defined between two values of the same type; `1 == "1"` is an
        // error rather than false. Referential `===`/`!==` only apply to reference
        // types, so primitives have no entries for them.
        foreach (var type in (ReadOnlySpan<TypeSymbol>)[TypeSymbol.Bool, TypeSymbol.NInt, TypeSymbol.NUInt])
        {
            AddSame(BinaryOperatorKind.Equals, BoundBinaryOperatorKind.Equal, type, TypeSymbol.Bool, EqualInstruction);
            AddSame(BinaryOperatorKind.NotEquals, BoundBinaryOperatorKind.NotEqual, type, TypeSymbol.Bool, NotEqualInstruction);
        }

        // String equality is structural (String.op_Equality), not referential.
        OperatorIL StringMethod(string name) => new()
        {
            Method = new(TypeSymbol.String, name, TypeSymbol.String, TypeSymbol.String, TypeSymbol.Bool),
        };
        var stringEqual = StringMethod("op_Equality");
        var stringNotEqual = StringMethod("op_Inequality");
        AddSame(BinaryOperatorKind.Equals, BoundBinaryOperatorKind.StringEqual, TypeSymbol.String, TypeSymbol.Bool, stringEqual);
        AddSame(BinaryOperatorKind.NotEquals, BoundBinaryOperatorKind.StringNotEqual, TypeSymbol.String, TypeSymbol.Bool, stringNotEqual);

        AddSame(BinaryOperatorKind.And, BoundBinaryOperatorKind.LogicalAnd, TypeSymbol.Bool, TypeSymbol.Bool, OperatorIL.None);
        AddSame(BinaryOperatorKind.Or, BoundBinaryOperatorKind.LogicalOr, TypeSymbol.Bool, TypeSymbol.Bool, OperatorIL.None);

        return table.ToFrozenDictionary();
    }

    private static FrozenDictionary<(UnaryOperatorKind, TypeSymbol), BoundUnaryOperator> BuildUnaryOperators()
    {
        var table = new Dictionary<(UnaryOperatorKind, TypeSymbol), BoundUnaryOperator>();

        void Add(UnaryOperatorKind syntaxKind, BoundUnaryOperatorKind kind, TypeSymbol type, OperatorIL il)
            => table.Add((syntaxKind, type), new BoundUnaryOperator(syntaxKind, kind, type, type, il));

        foreach (var type in ArithmeticTypes)
        {
            Add(UnaryOperatorKind.Plus, BoundUnaryOperatorKind.Identity, type, OperatorIL.None);

            // Negating an unsigned value has no unsigned result, so it is undefined.
            if (type.NumericKind != NumericKind.UnsignedInteger)
                Add(UnaryOperatorKind.Minus, BoundUnaryOperatorKind.Negation, type, Instruction(ILOpCode.Neg));
        }

        Add(UnaryOperatorKind.Not, BoundUnaryOperatorKind.LogicalNegation, TypeSymbol.Bool, new() { NegatesResult = true });

        // ++ and -- keep the variable's type, including narrow integers, and wrap
        // around: whether an increment overflows can't be known at compile time.
        foreach (var type in TypeSymbol.BuiltInTypes.Where(t => t.IsNumeric))
        {
            var increment = new OperatorIL
            {
                Constant = ConstantValue.Create(1).ConvertTo(type.SpecialType),
                OpCode = ILOpCode.Add,
                ResultConversion = WrapToType(type),
            };
            var decrement = increment with { OpCode = ILOpCode.Sub };
            Add(UnaryOperatorKind.PrefixIncrement, BoundUnaryOperatorKind.Increment, type, increment);
            Add(UnaryOperatorKind.PostfixIncrement, BoundUnaryOperatorKind.Increment, type, increment);
            Add(UnaryOperatorKind.PrefixDecrement, BoundUnaryOperatorKind.Decrement, type, decrement);
            Add(UnaryOperatorKind.PostfixDecrement, BoundUnaryOperatorKind.Decrement, type, decrement);
        }

        return table.ToFrozenDictionary();
    }

    private static OperatorIL Instruction(ILOpCode opCode) => new() { OpCode = opCode };

    /// <summary>
    /// The conversion that truncates the 32-bit result of arithmetic on an 8- or 16-bit
    /// integer back to that type, or <see langword="null"/> for wider types.
    /// </summary>
    private static ILOpCode? WrapToType(TypeSymbol type)
        => type.IsNarrowInteger ? Conversions.InstructionFor(type) : null;
}
