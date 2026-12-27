using System.Diagnostics;
using System.Globalization;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A value known at compile time, of a primitive type or <c>null</c>, such as that of a literal or of a .NET constant.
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
    /// The constant <c>null</c>.
    /// </summary>
    public static readonly ConstantValue Null = new(SpecialType.Nothing);

    /// <summary>
    /// Gets the primitive type of the value, or <see cref="SpecialType.Nothing"/> for <see cref="Null"/>, whose own type is
    /// <c>Nothing?</c>.
    /// </summary>
    public SpecialType Type { get; }

    /// <summary>
    /// Gets whether this is <see cref="Null"/>.
    /// </summary>
    public bool IsNull => Type == SpecialType.Nothing;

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
    /// Creates a constant of the type that <paramref name="value"/>, a boxed .NET primitive, a
    /// string or <see langword="null"/>, has in Silk. It is the inverse of <see cref="BoxedValue"/>.
    /// </summary>
    public static ConstantValue CreateFromBoxed(object? value) => value switch
    {
        null => Null,
        sbyte number => new(SpecialType.Int8, unchecked((ulong)number)),
        short number => new(SpecialType.Int16, unchecked((ulong)number)),
        int number => Create(number),
        long number => Create(number),
        byte number => new(SpecialType.UInt8, number),
        ushort number => new(SpecialType.UInt16, number),
        uint number => new(SpecialType.UInt32, number),
        ulong number => new(SpecialType.UInt64, number),
        float number => Create(number),
        double number => Create(number),
        char character => Create(character),
        bool flag => Create(flag),
        string text => Create(text),
        _ => throw new ArgumentException($"A value of type '{value.GetType()}' is not a constant in Silk.", nameof(value)),
    };

    /// <summary>
    /// Gets the value of an integer constant, or, for a <c>UInt64</c> above the largest
    /// <c>Long</c>, the <c>Long</c> with the same bits. Only a constant of a .NET type is that
    /// large: a literal fits in a <c>Long</c> and is only converted to types that hold it.
    /// </summary>
    public long Int64Value => IsInteger(Type) ? unchecked((long)_bits) : throw WrongType(nameof(Int64Value));

    /// <summary>
    /// Gets the value of a <c>Char</c> constant or a number without its fraction. That of a
    /// floating-point number too large for an <see cref="Int128"/> is the largest or smallest one.
    /// </summary>
    public Int128 IntegerPart => Type switch
    {
        SpecialType.UInt64 => _bits,
        SpecialType.Float or SpecialType.Double => Int128.CreateSaturating(_floatingPoint),
        // The bits are sign- or zero-extended, so they read back as the value.
        _ when IsInteger(Type) || Type == SpecialType.Char => unchecked((long)_bits),
        _ => throw WrongType(nameof(IntegerPart)),
    };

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
    /// metadata constants are written in. That of <see cref="Null"/> is <see langword="null"/>.
    /// </summary>
    public object? BoxedValue => Type switch
    {
        SpecialType.Nothing => null,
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
            // An Int128 compares exactly: a float-to-long cast saturates and would call Long.MaxValue exact.
            var value = IntegerPart;
            if (targetType.CanRepresent(value))
                return new(target, _bits);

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

    /// <summary>
    /// Converts this constant to the type <paramref name="target"/> as C# implicitly converts a
    /// value of its type: like <see cref="ConvertTo"/>, but an integer too large for a
    /// floating-point type becomes the nearest number of it.
    /// </summary>
    /// <returns>The converted constant, or <see langword="null"/> if there is no such conversion.</returns>
    public ConstantValue? Widen(SpecialType target)
    {
        if (target == Type)
            return this;

        if (IsInteger(Type) || Type == SpecialType.Char)
        {
            return target switch
            {
                SpecialType.Float => Create((float)IntegerPart),
                SpecialType.Double => Create((double)IntegerPart),
                _ => TypeSymbol.FromSpecialType(target).CanRepresent(IntegerPart) ? new(target, _bits) : null,
            };
        }

        return Type == SpecialType.Float && target == SpecialType.Double ? Create((double)SingleValue) : null;
    }

    /// <summary>
    /// Negates this constant, of the type of a numeric literal, as the operator <c>-</c> does at
    /// run time: the smallest value of an integer type stays as it is.
    /// </summary>
    public ConstantValue Negate() => Type switch
    {
        SpecialType.Int => Create(unchecked(-(int)Int64Value)),
        SpecialType.Long => Create(unchecked(-Int64Value)),
        SpecialType.Float => Create(-SingleValue),
        SpecialType.Double => Create(-DoubleValue),
        _ => throw WrongType(nameof(Negate)),
    };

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
        SpecialType.Nothing => "null",
        _ => ((IFormattable)BoxedValue!).ToString(format: null, CultureInfo.InvariantCulture),
    };

    private static bool IsInteger(SpecialType type) => TypeSymbol.FromSpecialType(type).IsInteger;

    private InvalidOperationException WrongType(string accessor)
        => new($"{accessor} is not defined for a {Type} constant.");
}
