using System.Reflection.Metadata;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a type in the Silk type system.
/// </summary>
/// <remarks>
/// The built-in types are the single source of truth for everything the compiler
/// needs to know about a primitive: its .NET representation and signature encoding,
/// the names it is registered under, and its numeric classification. Adding a
/// primitive type means adding an entry here (plus binder rules for its literals
/// and operators); the emitter looks everything else up from the model.
/// </remarks>
internal sealed class TypeSymbol : Symbol
{
    /// <summary>
    /// The 8-bit signed integer type (<c>System.SByte</c>).
    /// </summary>
    public static readonly TypeSymbol Int8 = Integer("Int8", typeof(sbyte), PrimitiveTypeCode.SByte, NumericKind.SignedInteger, 8);

    /// <summary>
    /// The 16-bit signed integer type (<c>System.Int16</c>).
    /// </summary>
    public static readonly TypeSymbol Int16 = Integer("Int16", typeof(short), PrimitiveTypeCode.Int16, NumericKind.SignedInteger, 16);

    /// <summary>
    /// The 32-bit signed integer type <c>Int32</c>, known by its alias <c>Int</c>.
    /// </summary>
    public static readonly TypeSymbol Int = Integer("Int", typeof(int), PrimitiveTypeCode.Int32, NumericKind.SignedInteger, 32, "Int32");

    /// <summary>
    /// The 64-bit signed integer type <c>Int64</c>, known by its alias <c>Long</c>.
    /// </summary>
    public static readonly TypeSymbol Long = Integer("Long", typeof(long), PrimitiveTypeCode.Int64, NumericKind.SignedInteger, 64, "Int64");

    /// <summary>
    /// The 8-bit unsigned integer type (<c>System.Byte</c>), also named <c>Byte</c>.
    /// </summary>
    public static readonly TypeSymbol UInt8 = Integer("UInt8", typeof(byte), PrimitiveTypeCode.Byte, NumericKind.UnsignedInteger, 8, "Byte");

    /// <summary>
    /// The 16-bit unsigned integer type (<c>System.UInt16</c>).
    /// </summary>
    public static readonly TypeSymbol UInt16 = Integer("UInt16", typeof(ushort), PrimitiveTypeCode.UInt16, NumericKind.UnsignedInteger, 16);

    /// <summary>
    /// The 32-bit unsigned integer type (<c>System.UInt32</c>).
    /// </summary>
    public static readonly TypeSymbol UInt32 = Integer("UInt32", typeof(uint), PrimitiveTypeCode.UInt32, NumericKind.UnsignedInteger, 32);

    /// <summary>
    /// The 64-bit unsigned integer type (<c>System.UInt64</c>).
    /// </summary>
    public static readonly TypeSymbol UInt64 = Integer("UInt64", typeof(ulong), PrimitiveTypeCode.UInt64, NumericKind.UnsignedInteger, 64);

    /// <summary>
    /// The 32-bit IEEE 754 floating-point type (<c>System.Single</c>).
    /// </summary>
    public static readonly TypeSymbol Float = new("Float", typeof(float), PrimitiveTypeCode.Single, ToStringConversion.InvariantCulture, NumericKind.FloatingPoint, bitWidth: 32);

    /// <summary>
    /// The 64-bit IEEE 754 floating-point type (<c>System.Double</c>).
    /// </summary>
    public static readonly TypeSymbol Double = new("Double", typeof(double), PrimitiveTypeCode.Double, ToStringConversion.InvariantCulture, NumericKind.FloatingPoint, bitWidth: 64);

    /// <summary>
    /// The UTF-16 code unit type (<c>System.Char</c>). It is not numeric: it supports
    /// comparison and equality, but not arithmetic.
    /// </summary>
    public static readonly TypeSymbol Char = NonNumeric("Char", typeof(char), PrimitiveTypeCode.Char, ToStringConversion.InvariantCulture);

    /// <summary>
    /// The string type.
    /// </summary>
    public static readonly TypeSymbol String = NonNumeric("String", typeof(string), PrimitiveTypeCode.String, ToStringConversion.Identity);

    /// <summary>
    /// The boolean type.
    /// </summary>
    public static readonly TypeSymbol Bool = NonNumeric("Bool", typeof(bool), PrimitiveTypeCode.Boolean, ToStringConversion.BoolKeyword);

    /// <summary>
    /// The unit type (void).
    /// </summary>
    public static readonly TypeSymbol Unit = NonNumeric("Unit", typeof(void), signatureCode: null, ToStringConversion.None);

    /// <summary>
    /// The bottom type: it has no values, and converts to every type. Expressions
    /// that never complete normally, such as <c>return</c>, have this type (rule 3.4).
    /// It cannot yet be written in a type annotation.
    /// </summary>
    public static readonly TypeSymbol Nothing = NonNumeric("Nothing", clrType: null, signatureCode: null, ToStringConversion.None);

    /// <summary>
    /// The error type used for error recovery during binding.
    /// </summary>
    public static readonly TypeSymbol Error = NonNumeric("?", clrType: null, signatureCode: null, ToStringConversion.None);

    private TypeSymbol(
        string name,
        Type? clrType,
        PrimitiveTypeCode? signatureCode,
        ToStringConversion toStringConversion,
        NumericKind numericKind,
        int bitWidth,
        params ReadOnlySpan<string> aliases)
    {
        NumericKind = numericKind;
        BitWidth = bitWidth;
        Name = name;
        ClrType = clrType;
        SignatureCode = signatureCode;
        ToStringConversion = toStringConversion;
        Aliases = [.. aliases];
    }

    private static TypeSymbol Integer(string name, Type clrType, PrimitiveTypeCode code, NumericKind kind, int bitWidth, params ReadOnlySpan<string> aliases)
        => new(name, clrType, code, ToStringConversion.InvariantCulture, kind, bitWidth, aliases);

    private static TypeSymbol NonNumeric(string name, Type? clrType, PrimitiveTypeCode? signatureCode, ToStringConversion toStringConversion)
        => new(name, clrType, signatureCode, toStringConversion, NumericKind.None, bitWidth: 0);

    /// <summary>
    /// Gets the built-in types that are registered in the global scope.
    /// </summary>
    public static IReadOnlyList<TypeSymbol> BuiltInTypes { get; } =
    [
        Int8, Int16, Int, Long, UInt8, UInt16, UInt32, UInt64, Float, Double, Char, String, Bool, Unit,
    ];

    /// <summary>
    /// Gets whether <paramref name="value"/> is representable in this integer type.
    /// </summary>
    public bool CanRepresent(long value) => NumericKind switch
    {
        NumericKind.SignedInteger => value >= -(1L << (BitWidth - 1)) && (BitWidth == 64 || value < 1L << (BitWidth - 1)),
        NumericKind.UnsignedInteger => value >= 0 && (BitWidth == 64 || value < 1L << BitWidth),
        _ => false,
    };

    /// <inheritdoc/>
    public override string Name { get; }

    /// <summary>
    /// Gets the alternative names this type is also registered under (e.g. <c>Int32</c> for <c>Int</c>).
    /// </summary>
    public IReadOnlyList<string> Aliases { get; }

    /// <summary>
    /// Gets the .NET type this type maps to (<see cref="void"/> for <c>Unit</c>), or
    /// <see langword="null"/> for <see cref="Error"/>.
    /// </summary>
    public Type? ClrType { get; }

    /// <summary>
    /// Gets the code used to encode this type in metadata signatures, or
    /// <see langword="null"/> for types that have no value (<c>Unit</c>) or are erroneous.
    /// </summary>
    public PrimitiveTypeCode? SignatureCode { get; }

    /// <summary>
    /// Gets how a value of this type converts to a <c>String</c>.
    /// </summary>
    public ToStringConversion ToStringConversion { get; }

    /// <summary>
    /// Gets whether this is a signed integer, unsigned integer or floating-point type.
    /// </summary>
    public NumericKind NumericKind { get; }

    /// <summary>
    /// Gets the size of a numeric type in bits (0 for non-numeric types).
    /// </summary>
    public int BitWidth { get; }

    /// <summary>
    /// Gets whether this is a numeric type.
    /// </summary>
    public bool IsNumeric => NumericKind is not NumericKind.None;

    /// <summary>
    /// Gets whether this is a signed or unsigned integer type.
    /// </summary>
    public bool IsInteger => NumericKind is NumericKind.SignedInteger or NumericKind.UnsignedInteger;

    /// <summary>
    /// Gets whether this is an 8- or 16-bit integer type. Arithmetic promotes
    /// these to <c>Int</c>, as in Kotlin and C#.
    /// </summary>
    public bool IsNarrowInteger => IsInteger && BitWidth < 32;

    /// <summary>
    /// Gets whether expressions of this type produce a value (every type except
    /// <c>Unit</c>, <c>Nothing</c> and the error type).
    /// </summary>
    public bool HasValue => SignatureCode is not null;
}
