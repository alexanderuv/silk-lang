using System.Diagnostics;
using System.Globalization;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A value known at compile time, of a primitive type: a literal, or a literal
/// converted implicitly to a wider numeric type.
/// </summary>
/// <remarks>
/// Conversions between constants are computed here, without reflection, and are exact:
/// <see cref="ConvertTo"/> refuses any conversion that would lose data, as the language
/// only converts constants implicitly when the value is kept.
/// </remarks>
internal sealed class ConstantValue : IEquatable<ConstantValue>
{
    // An integer's two's-complement bits (sign-extended for signed types, zero-extended
    // for unsigned ones), a Char's code unit, or a Bool as 0 or 1.
    private readonly ulong _bits;

    // A Float or Double; a Float is held as the Double of the same value.
    private readonly double _floatingPoint;

    private readonly string? _string;

    private ConstantValue(SpecialType type, ulong bits = 0, double floatingPoint = 0, string? text = null)
    {
        Type = type;
        _bits = bits;
        _floatingPoint = floatingPoint;
        _string = text;
    }

    /// <summary>
    /// Gets the primitive type of the value.
    /// </summary>
    public SpecialType Type { get; }

    /// <summary>
    /// Creates an <c>Int</c> constant.
    /// </summary>
    public static ConstantValue Create(int value) => new(SpecialType.Int, unchecked((ulong)value));

    /// <summary>
    /// Creates a <c>Long</c> constant.
    /// </summary>
    public static ConstantValue Create(long value) => new(SpecialType.Long, unchecked((ulong)value));

    /// <summary>
    /// Creates a <c>Float</c> constant.
    /// </summary>
    public static ConstantValue Create(float value) => new(SpecialType.Float, floatingPoint: value);

    /// <summary>
    /// Creates a <c>Double</c> constant.
    /// </summary>
    public static ConstantValue Create(double value) => new(SpecialType.Double, floatingPoint: value);

    /// <summary>
    /// Creates a <c>Char</c> constant.
    /// </summary>
    public static ConstantValue Create(char value) => new(SpecialType.Char, value);

    /// <summary>
    /// Creates a <c>String</c> constant.
    /// </summary>
    public static ConstantValue Create(string value) => new(SpecialType.String, text: value);

    /// <summary>
    /// Creates a <c>Bool</c> constant.
    /// </summary>
    public static ConstantValue Create(bool value) => new(SpecialType.Bool, value ? 1UL : 0UL);

    /// <summary>
    /// Gets the value of an integer constant. Every integer constant fits in a
    /// <c>Long</c>, as it comes from an integer literal.
    /// </summary>
    public long Int64Value => IsInteger(Type) ? unchecked((long)_bits) : throw WrongType(nameof(Int64Value));

    /// <summary>
    /// Gets the value of a <c>Float</c> constant.
    /// </summary>
    public float SingleValue => Type == SpecialType.Float ? (float)_floatingPoint : throw WrongType(nameof(SingleValue));

    /// <summary>
    /// Gets the value of a <c>Double</c> constant.
    /// </summary>
    public double DoubleValue => Type == SpecialType.Double ? _floatingPoint : throw WrongType(nameof(DoubleValue));

    /// <summary>
    /// Gets the value of a <c>Char</c> constant.
    /// </summary>
    public char CharValue => Type == SpecialType.Char ? (char)_bits : throw WrongType(nameof(CharValue));

    /// <summary>
    /// Gets the value of a <c>Bool</c> constant.
    /// </summary>
    public bool BooleanValue => Type == SpecialType.Bool ? _bits != 0 : throw WrongType(nameof(BooleanValue));

    /// <summary>
    /// Gets the value of a <c>String</c> constant.
    /// </summary>
    public string StringValue => Type == SpecialType.String ? _string! : throw WrongType(nameof(StringValue));

    /// <summary>
    /// Gets the value boxed as the .NET primitive that represents its type, the form
    /// metadata constants are written in.
    /// </summary>
    public object BoxedValue => Type switch
    {
        SpecialType.Int8 => unchecked((sbyte)_bits),
        SpecialType.Int16 => unchecked((short)_bits),
        SpecialType.Int => unchecked((int)_bits),
        SpecialType.Long => unchecked((long)_bits),
        SpecialType.UInt8 => unchecked((byte)_bits),
        SpecialType.UInt16 => unchecked((ushort)_bits),
        SpecialType.UInt32 => unchecked((uint)_bits),
        SpecialType.UInt64 => _bits,
        SpecialType.Float => (float)_floatingPoint,
        SpecialType.Double => _floatingPoint,
        SpecialType.Char => (char)_bits,
        SpecialType.Bool => _bits != 0,
        SpecialType.String => _string!,
        _ => throw new UnreachableException($"A {Type} constant has no value."),
    };

    /// <summary>
    /// Converts this constant to the type <paramref name="target"/>, keeping its value
    /// exactly. A constant converts to its own type, of any kind, as itself. Otherwise
    /// an integer or <c>Char</c> converts to an integer type that holds it or to a
    /// floating-point type that represents it exactly, and a <c>Float</c> to a <c>Double</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The conversion is not one of these, or <paramref name="target"/> cannot hold the value.
    /// </exception>
    public ConstantValue ConvertTo(SpecialType target)
    {
        if (target == Type)
            return this;

        var targetType = TypeSymbol.FromSpecialType(target);
        if (IsInteger(Type) || Type == SpecialType.Char)
        {
            var value = IsSigned(Type) ? (Int128)unchecked((long)_bits) : _bits;
            if (targetType.IsInteger && Fits(value, targetType))
                return new(target, unchecked((ulong)value));
            if (target == SpecialType.Float && (Int128)(float)value == value)
                return new(target, floatingPoint: (float)value);
            if (target == SpecialType.Double && (Int128)(double)value == value)
                return new(target, floatingPoint: (double)value);
        }
        else if (Type == SpecialType.Float && target == SpecialType.Double)
        {
            return new(target, floatingPoint: _floatingPoint);
        }

        throw new InvalidOperationException($"The {Type} constant {this} does not convert exactly to {target}.");
    }

    /// <inheritdoc/>
    public bool Equals(ConstantValue? other)
        => other is not null
            && Type == other.Type
            && _bits == other._bits
            && BitConverter.DoubleToInt64Bits(_floatingPoint) == BitConverter.DoubleToInt64Bits(other._floatingPoint)
            && _string == other._string;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as ConstantValue);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Type, _bits, BitConverter.DoubleToInt64Bits(_floatingPoint), _string);

    /// <summary>
    /// Formats the value invariantly, with <c>Char</c> and <c>String</c> values quoted.
    /// </summary>
    public override string ToString() => Type switch
    {
        SpecialType.Char => $"'{CharValue}'",
        SpecialType.String => $"\"{StringValue}\"",
        SpecialType.Bool => BooleanValue ? "true" : "false",
        _ => ((IFormattable)BoxedValue).ToString(format: null, CultureInfo.InvariantCulture),
    };

    private static bool IsInteger(SpecialType type) => TypeSymbol.FromSpecialType(type).IsInteger;

    private static bool IsSigned(SpecialType type) => TypeSymbol.FromSpecialType(type).NumericKind == NumericKind.SignedInteger;

    private static bool Fits(Int128 value, TypeSymbol type)
    {
        var width = type.BitWidth;
        return type.NumericKind == NumericKind.SignedInteger
            ? value >= -(Int128.One << (width - 1)) && value < Int128.One << (width - 1)
            : value >= 0 && value < Int128.One << width;
    }

    private InvalidOperationException WrongType(string accessor)
        => new($"{accessor} is not defined for a {Type} constant.");
}
