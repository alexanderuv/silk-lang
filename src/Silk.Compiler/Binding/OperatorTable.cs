using System.Collections.Frozen;
using System.Diagnostics;
using System.Globalization;
using System.Reflection.Metadata;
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
/// Adding an operator or a type means adding entries here.
/// </remarks>
internal static class OperatorTable
{
    private static readonly FrozenDictionary<(BinaryOperatorKind, TypeSymbol, TypeSymbol), BoundBinaryOperator> BinaryOperators = BuildBinaryOperators();
    private static readonly FrozenDictionary<(UnaryOperatorKind, TypeSymbol), BoundUnaryOperator> UnaryOperators = BuildUnaryOperators();

    /// <summary>
    /// Applies binary operator <paramref name="kind"/> to two bound operands. The
    /// operands are converted, in order:
    /// <list type="number">
    /// <item>an unsuffixed integer literal adopts the other operand's numeric type when it fits exactly;</item>
    /// <item>signed and unsigned integer operands are left as they are: they never mix;</item>
    /// <item>two 8- or 16-bit integer operands (or one and an <c>Int</c> literal) are both promoted to <c>Int</c>, as in Kotlin and C#;</item>
    /// <item>otherwise, if one operand's type converts implicitly to the other's, it is widened to it.</item>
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
        var (leftType, rightType) = OperandTypes(left.Type, leftIsNarrow, right.Type, rightIsNarrow);

        if (BinaryOperators.GetValueOrDefault((kind, leftType, rightType)) is { } op)
            return new(new BoundBinaryExpression(syntax, ConvertTo(left, op.LeftType), op, ConvertTo(right, op.RightType)), null);

        var mixesDefinedTypes = leftType != rightType && leftType.IsNumeric && rightType.IsNumeric &&
            LookupBinary(kind, leftType, leftType) is not null && LookupBinary(kind, rightType, rightType) is not null;
        return new(null, mixesDefinedTypes ? Conversions.WhyNoCommonType(leftType, rightType) : null);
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
        var (leftType, rightType) = OperandTypes(left, left.IsNarrowInteger, right, right.IsNarrowInteger);
        return BinaryOperators.GetValueOrDefault((kind, leftType, rightType));
    }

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
    /// Gets the source spelling of a unary operator, for diagnostics.
    /// </summary>
    public static string Spelling(UnaryOperatorKind kind) => kind switch
    {
        UnaryOperatorKind.Plus => "+",
        UnaryOperatorKind.Minus => "-",
        UnaryOperatorKind.Not => "!",
        UnaryOperatorKind.PrefixIncrement or UnaryOperatorKind.PostfixIncrement => "++",
        UnaryOperatorKind.PrefixDecrement or UnaryOperatorKind.PostfixDecrement => "--",
        UnaryOperatorKind.NotNull => "!!",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>
    /// The promotion of an 8- or 16-bit integer operand to <c>Int</c>, as in Kotlin and C#.
    /// </summary>
    private static TypeSymbol Promote(TypeSymbol type) => type.IsNarrowInteger ? TypeSymbol.Int : type;

    /// <summary>
    /// The types two operands convert to before the operator applies (steps 2 to 4 of
    /// <see cref="ApplyBinary"/>). An operand counts as narrow when its type is an 8- or
    /// 16-bit integer, or when it is an <c>Int</c> literal next to one.
    /// </summary>
    private static (TypeSymbol Left, TypeSymbol Right) OperandTypes(TypeSymbol left, bool leftIsNarrow, TypeSymbol right, bool rightIsNarrow)
    {
        var literalJoinsNarrow = leftIsNarrow != left.IsNarrowInteger || rightIsNarrow != right.IsNarrowInteger;
        if (Conversions.IsSignedUnsignedMix(left, right) && !literalJoinsNarrow)
            return (left, right);

        if (leftIsNarrow && rightIsNarrow)
            return (Promote(left), Promote(right));

        if (left.IsNumeric && right.IsNumeric && left != right)
        {
            if (Conversions.IsImplicit(left, right))
                return (right, right);
            if (Conversions.IsImplicit(right, left))
                return (left, left);
        }

        return (left, right);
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

        var value = Convert.ToInt64(literal.Value);
        var fits = otherType.IsInteger
            ? otherType.CanRepresent(value)
            : otherType.NumericKind == NumericKind.FloatingPoint && Conversions.IsExactlyRepresentable(value, otherType);

        return fits ? literal.AdaptTo(otherType) : operand;
    }

    private static BoundExpression ConvertTo(BoundExpression operand, TypeSymbol type)
        => operand.Type == type ? operand : new BoundConversionExpression(operand, type);

    private static bool IsIncrement(UnaryOperatorKind kind)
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
        var boolEqual = new OperatorIL { OpCode = ILOpCode.Ceq, BranchWhenTrue = ILOpCode.Beq, BranchWhenFalse = ILOpCode.Bne_un };
        AddSame(BinaryOperatorKind.Equals, BoundBinaryOperatorKind.Equal, TypeSymbol.Bool, TypeSymbol.Bool, boolEqual);
        AddSame(BinaryOperatorKind.NotEquals, BoundBinaryOperatorKind.NotEqual, TypeSymbol.Bool, TypeSymbol.Bool,
            boolEqual with { NegatesResult = true, BranchWhenTrue = ILOpCode.Bne_un, BranchWhenFalse = ILOpCode.Beq });

        // String equality is structural (String.op_Equality), not referential.
        OperatorIL StringMethod(string name) => new()
        {
            Method = new(TypeSymbol.String, name, TypeSymbol.String, TypeSymbol.String, TypeSymbol.Bool),
        };
        var stringEqual = StringMethod("op_Equality");
        var stringNotEqual = StringMethod("op_Inequality");
        AddSame(BinaryOperatorKind.Equals, BoundBinaryOperatorKind.StringEqual, TypeSymbol.String, TypeSymbol.Bool, stringEqual);
        AddSame(BinaryOperatorKind.NotEquals, BoundBinaryOperatorKind.StringNotEqual, TypeSymbol.String, TypeSymbol.Bool, stringNotEqual);

        // `String + value` accepts a value of any type on the right, as in Kotlin;
        // `value + String` is not concatenation.
        foreach (var type in TypeSymbol.BuiltInTypes.Where(t => t.HasValue))
            Add(BinaryOperatorKind.Add, BoundBinaryOperatorKind.StringConcatenation, TypeSymbol.String, type, TypeSymbol.String, OperatorIL.None);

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
            var clrType = type.ClrType ?? throw new UnreachableException($"'{type.Name}' has no CLR type.");
            var increment = new OperatorIL
            {
                Constant = Convert.ChangeType(1, clrType, CultureInfo.InvariantCulture),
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
    {
        if (!type.IsNarrowInteger)
            return null;

        return (type.BitWidth, type.NumericKind == NumericKind.SignedInteger) switch
        {
            (8, true) => ILOpCode.Conv_i1,
            (8, false) => ILOpCode.Conv_u1,
            (16, true) => ILOpCode.Conv_i2,
            _ => ILOpCode.Conv_u2,
        };
    }
}
