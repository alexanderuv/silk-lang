using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The single place that defines which operators exist for which operand types,
/// what they produce, and how they are emitted.
/// </summary>
/// <remarks>
/// Operands are looked up after the binder has applied the language's operand
/// conversions, so the table only lists operators over exact types. Adding an
/// operator or a type means adding entries here, not new binder code paths.
/// </remarks>
public static class OperatorTable
{
    private static readonly Dictionary<(BinaryOperatorKind, TypeSymbol, TypeSymbol), BoundBinaryOperator> BinaryOperators = BuildBinaryOperators();
    private static readonly Dictionary<(UnaryOperatorKind, TypeSymbol), BoundUnaryOperator> UnaryOperators = BuildUnaryOperators();

    /// <summary>
    /// Finds the binary operator <paramref name="kind"/> for the operand types, or
    /// <see langword="null"/> if it is not defined for them.
    /// </summary>
    public static BoundBinaryOperator? LookupBinary(BinaryOperatorKind kind, TypeSymbol left, TypeSymbol right)
        => BinaryOperators.GetValueOrDefault((kind, left, right));

    /// <summary>
    /// Finds the unary operator <paramref name="kind"/> for the operand type, or
    /// <see langword="null"/> if it is not defined for it.
    /// </summary>
    public static BoundUnaryOperator? LookupUnary(UnaryOperatorKind kind, TypeSymbol operand)
        => UnaryOperators.GetValueOrDefault((kind, operand));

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
    /// The types arithmetic is defined over. Narrower integers are promoted to
    /// <c>Int</c> by the binder before lookup.
    /// </summary>
    private static IEnumerable<TypeSymbol> ArithmeticTypes
        => TypeSymbol.BuiltInTypes.Where(t => t.IsNumeric && !t.IsNarrowInteger);

    private static Dictionary<(BinaryOperatorKind, TypeSymbol, TypeSymbol), BoundBinaryOperator> BuildBinaryOperators()
    {
        var table = new Dictionary<(BinaryOperatorKind, TypeSymbol, TypeSymbol), BoundBinaryOperator>();

        void Add(BinaryOperatorKind syntaxKind, BoundBinaryOperatorKind kind, TypeSymbol left, TypeSymbol right, TypeSymbol result)
            => table.Add((syntaxKind, left, right), new BoundBinaryOperator(syntaxKind, kind, left, right, result));

        foreach (var type in ArithmeticTypes)
        {
            Add(BinaryOperatorKind.Add, BoundBinaryOperatorKind.Addition, type, type, type);
            Add(BinaryOperatorKind.Subtract, BoundBinaryOperatorKind.Subtraction, type, type, type);
            Add(BinaryOperatorKind.Multiply, BoundBinaryOperatorKind.Multiplication, type, type, type);
            Add(BinaryOperatorKind.Divide, BoundBinaryOperatorKind.Division, type, type, type);
            Add(BinaryOperatorKind.Modulo, BoundBinaryOperatorKind.Remainder, type, type, type);
        }

        return table;
    }

    private static Dictionary<(UnaryOperatorKind, TypeSymbol), BoundUnaryOperator> BuildUnaryOperators()
    {
        var table = new Dictionary<(UnaryOperatorKind, TypeSymbol), BoundUnaryOperator>();

        void Add(UnaryOperatorKind syntaxKind, BoundUnaryOperatorKind kind, TypeSymbol operand, TypeSymbol result)
            => table.Add((syntaxKind, operand), new BoundUnaryOperator(syntaxKind, kind, operand, result));

        foreach (var type in ArithmeticTypes)
        {
            Add(UnaryOperatorKind.Plus, BoundUnaryOperatorKind.Identity, type, type);

            // Negating an unsigned value has no unsigned result, so it is undefined.
            if (type.NumericKind != NumericKind.UnsignedInteger)
                Add(UnaryOperatorKind.Minus, BoundUnaryOperatorKind.Negation, type, type);
        }

        return table;
    }
}
