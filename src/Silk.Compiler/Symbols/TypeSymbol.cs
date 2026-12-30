using System.Diagnostics;

namespace Silk.Compiler.Symbols;

/// <summary>
/// Represents a type in the Silk type system.
/// </summary>
/// <remarks>
/// <para>
/// A type is one of a fixed set of kinds: a <see cref="PrimitiveTypeSymbol"/>, a
/// <see cref="NamedTypeSymbol"/>, a <see cref="ConstructedTypeSymbol"/>, a
/// <see cref="NullableTypeSymbol"/>, a <see cref="FunctionTypeSymbol"/>, an
/// <see cref="ArrayTypeSymbol"/> or the <see cref="ErrorTypeSymbol"/>. The model describes
/// types only in Silk's own terms; the emitter maps it to metadata.
/// </para>
/// <para>
/// Types have one equality rule, used by <c>==</c>, <see cref="Equals(TypeSymbol?)"/>
/// and hashing alike: constructed, nullable, function and array types are equal
/// when their parts are, and every other type is equal only to itself.
/// </para>
/// </remarks>
internal abstract class TypeSymbol : Symbol, IEquatable<TypeSymbol>
{
    /// <summary>
    /// The root type, <c>System.Object</c>: every value converts to it.
    /// </summary>
    public static readonly PrimitiveTypeSymbol Any = new(SpecialType.Any, ToStringConversion.OwnMethod, NumericKind.None, 0);

    /// <summary>
    /// The 8-bit signed integer type.
    /// </summary>
    public static readonly PrimitiveTypeSymbol Int8 = new(SpecialType.Int8, ToStringConversion.InvariantCulture, NumericKind.SignedInteger, 8);

    /// <summary>
    /// The 16-bit signed integer type.
    /// </summary>
    public static readonly PrimitiveTypeSymbol Int16 = new(SpecialType.Int16, ToStringConversion.InvariantCulture, NumericKind.SignedInteger, 16);

    /// <summary>
    /// The 32-bit signed integer type <c>Int</c>, also named <c>Int32</c>.
    /// </summary>
    public static readonly PrimitiveTypeSymbol Int = new(SpecialType.Int, ToStringConversion.InvariantCulture, NumericKind.SignedInteger, 32, "Int32");

    /// <summary>
    /// The 64-bit signed integer type <c>Long</c>, also named <c>Int64</c>.
    /// </summary>
    public static readonly PrimitiveTypeSymbol Long = new(SpecialType.Long, ToStringConversion.InvariantCulture, NumericKind.SignedInteger, 64, "Int64");

    /// <summary>
    /// The 8-bit unsigned integer type, also named <c>Byte</c>.
    /// </summary>
    public static readonly PrimitiveTypeSymbol UInt8 = new(SpecialType.UInt8, ToStringConversion.InvariantCulture, NumericKind.UnsignedInteger, 8, "Byte");

    /// <summary>
    /// The 16-bit unsigned integer type.
    /// </summary>
    public static readonly PrimitiveTypeSymbol UInt16 = new(SpecialType.UInt16, ToStringConversion.InvariantCulture, NumericKind.UnsignedInteger, 16);

    /// <summary>
    /// The 32-bit unsigned integer type.
    /// </summary>
    public static readonly PrimitiveTypeSymbol UInt32 = new(SpecialType.UInt32, ToStringConversion.InvariantCulture, NumericKind.UnsignedInteger, 32);

    /// <summary>
    /// The 64-bit unsigned integer type.
    /// </summary>
    public static readonly PrimitiveTypeSymbol UInt64 = new(SpecialType.UInt64, ToStringConversion.InvariantCulture, NumericKind.UnsignedInteger, 64);

    /// <summary>
    /// The signed integer type as wide as a pointer, <c>System.IntPtr</c>. It is not numeric: it
    /// has no literals and no implicit numeric conversions.
    /// </summary>
    public static readonly PrimitiveTypeSymbol NInt = new(SpecialType.NInt, ToStringConversion.NativeInteger, NumericKind.None, 0);

    /// <summary>
    /// The unsigned integer type as wide as a pointer, <c>System.UIntPtr</c>, which is not
    /// numeric for the same reasons as <see cref="NInt"/>.
    /// </summary>
    public static readonly PrimitiveTypeSymbol NUInt = new(SpecialType.NUInt, ToStringConversion.NativeInteger, NumericKind.None, 0);

    /// <summary>
    /// The 32-bit IEEE 754 floating-point type.
    /// </summary>
    public static readonly PrimitiveTypeSymbol Float = new(SpecialType.Float, ToStringConversion.InvariantCulture, NumericKind.FloatingPoint, 32);

    /// <summary>
    /// The 64-bit IEEE 754 floating-point type.
    /// </summary>
    public static readonly PrimitiveTypeSymbol Double = new(SpecialType.Double, ToStringConversion.InvariantCulture, NumericKind.FloatingPoint, 64);

    /// <summary>
    /// The UTF-16 code unit type. It is not numeric: it supports comparison and
    /// equality, but not arithmetic.
    /// </summary>
    public static readonly PrimitiveTypeSymbol Char = new(SpecialType.Char, ToStringConversion.InvariantCulture, NumericKind.None, 0);

    /// <summary>
    /// The string type.
    /// </summary>
    public static readonly PrimitiveTypeSymbol String = new(SpecialType.String, ToStringConversion.Identity, NumericKind.None, 0);

    /// <summary>
    /// The boolean type.
    /// </summary>
    public static readonly PrimitiveTypeSymbol Bool = new(SpecialType.Bool, ToStringConversion.BoolKeyword, NumericKind.None, 0);

    /// <summary>
    /// The unit type (void).
    /// </summary>
    public static readonly PrimitiveTypeSymbol Unit = new(SpecialType.Unit, ToStringConversion.None, NumericKind.None, 0);

    /// <summary>
    /// The bottom type: it has no values, and converts to every type. Expressions
    /// that never complete normally, such as <c>return</c>, have this type.
    /// It can be written only as the return type of a function.
    /// </summary>
    public static readonly PrimitiveTypeSymbol Nothing = new(SpecialType.Nothing, ToStringConversion.None, NumericKind.None, 0);

    /// <summary>
    /// The type <c>Nothing?</c> of <c>null</c> where nothing gives it another one. It converts to every
    /// nullable type and to no other. No annotation can name it, and no variable has it.
    /// </summary>
    public static readonly NullableTypeSymbol Null = new(Nothing);

    /// <summary>
    /// The error type used for error recovery during binding.
    /// </summary>
    public static readonly ErrorTypeSymbol Error = new();

    /// <summary>
    /// Gets the built-in types that are registered in the global scope.
    /// </summary>
    public static IReadOnlyList<PrimitiveTypeSymbol> BuiltInTypes { get; } =
    [
        Any, Int8, Int16, Int, Long, UInt8, UInt16, UInt32, UInt64, NInt, NUInt, Float, Double, Char, String, Bool, Unit,
    ];

    /// <summary>
    /// Gets the primitive type identified by <paramref name="specialType"/>.
    /// </summary>
    public static PrimitiveTypeSymbol FromSpecialType(SpecialType specialType) => specialType switch
    {
        SpecialType.Any => Any,
        SpecialType.Int8 => Int8,
        SpecialType.Int16 => Int16,
        SpecialType.Int => Int,
        SpecialType.Long => Long,
        SpecialType.UInt8 => UInt8,
        SpecialType.UInt16 => UInt16,
        SpecialType.UInt32 => UInt32,
        SpecialType.UInt64 => UInt64,
        SpecialType.NInt => NInt,
        SpecialType.NUInt => NUInt,
        SpecialType.Float => Float,
        SpecialType.Double => Double,
        SpecialType.Char => Char,
        SpecialType.String => String,
        SpecialType.Bool => Bool,
        SpecialType.Unit => Unit,
        SpecialType.Nothing => Nothing,
        _ => throw new UnreachableException($"Unknown special type {specialType}."),
    };

    /// <summary>
    /// Gets how a value of this type converts to a <c>String</c>.
    /// </summary>
    public virtual ToStringConversion ToStringConversion => HasValue ? ToStringConversion.OwnMethod : ToStringConversion.None;

    /// <summary>
    /// Gets whether this is a signed integer, unsigned integer or floating-point type.
    /// </summary>
    public virtual NumericKind NumericKind => NumericKind.None;

    /// <summary>
    /// Gets the size of a numeric type in bits (0 for non-numeric types).
    /// </summary>
    public virtual int BitWidth => 0;

    /// <summary>
    /// Gets whether expressions of this type produce a value (every type except
    /// <c>Unit</c>, <c>Nothing</c> and the error type).
    /// </summary>
    public virtual bool HasValue => true;

    /// <summary>
    /// Gets whether a variable of this type holds the value itself, as a .NET struct or enum
    /// does, and not a reference to an object.
    /// </summary>
    public virtual bool IsValueType => false;

    /// <summary>
    /// Gets whether this is an interface, of the program or of .NET.
    /// </summary>
    public virtual bool IsInterface => false;

    /// <summary>
    /// Gets whether this is an enum, whose values are those of an integer type.
    /// </summary>
    public virtual bool IsEnum => false;

    /// <summary>
    /// Gets this type without its <c>?</c>.
    /// </summary>
    public TypeSymbol NonNullable => this is NullableTypeSymbol { UnderlyingType: var underlying } ? underlying : this;

    /// <summary>
    /// Gets the type of the elements if this is an array, also one of arrays, and otherwise this type itself, without its <c>?</c>.
    /// </summary>
    public TypeSymbol WithoutArrays => NonNullable is ArrayTypeSymbol array ? array.ElementType.WithoutArrays : NonNullable;

    /// <summary>
    /// Gets whether a value of this type is a reference that may be null. A value type with <c>?</c> is a type of its own.
    /// </summary>
    public bool MayBeNullReference => this is NullableTypeSymbol { IsValueType: false };

    /// <summary>
    /// Gets whether a value of this type is never a null reference. Of a type with an error, which has been reported, neither this
    /// nor <see cref="MayBeNullReference"/> is known, so both are <see langword="false"/>.
    /// </summary>
    public bool IsNeverNullReference => !MayBeNullReference && this != Error;

    /// <summary>
    /// Gets the type that .NET has for this one: a nullable reference type is the same type there as the one without <c>?</c>,
    /// and <c>Nothing</c> is <c>void</c>, as <c>Unit</c> is.
    /// </summary>
    public TypeSymbol DotNetType => IsValueType ? this : this == Nothing ? Unit : NonNullable;

    /// <summary>
    /// Gets the <see cref="DotNetType"/> without what an array says about null for its elements, which the runtime does not know either.
    /// </summary>
    public TypeSymbol WithoutNulls => DotNetType is ArrayTypeSymbol array ? array.WithoutNullability : DotNetType;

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
    /// these to <c>Int</c>.
    /// </summary>
    public bool IsNarrowInteger => IsInteger && BitWidth < 32;

    /// <summary>
    /// Gets the smallest and the largest value of this integer type.
    /// </summary>
    public (Int128 Min, Int128 Max) IntegerRange => NumericKind switch
    {
        NumericKind.SignedInteger => (-(Int128.One << (BitWidth - 1)), (Int128.One << (BitWidth - 1)) - 1),
        NumericKind.UnsignedInteger => (0, (Int128.One << BitWidth) - 1),
        _ => throw new InvalidOperationException($"'{Name}' is not an integer type."),
    };

    /// <summary>
    /// Gets whether <paramref name="value"/> is representable in this type, and this is an integer type.
    /// </summary>
    public bool CanRepresent(Int128 value) => IsInteger && IntegerRange is var (min, max) && value >= min && value <= max;

    /// <summary>
    /// Gets whether <paramref name="other"/> is the same type as this one.
    /// </summary>
    public abstract bool Equals(TypeSymbol? other);

    /// <inheritdoc/>
    public sealed override bool Equals(object? obj) => obj is TypeSymbol other && Equals(other);

    /// <inheritdoc/>
    public abstract override int GetHashCode();

    /// <inheritdoc/>
    public sealed override string ToString() => Name;

    /// <summary>
    /// Gets whether <paramref name="left"/> and <paramref name="right"/> are the same type.
    /// </summary>
    public static bool operator ==(TypeSymbol? left, TypeSymbol? right)
        => ReferenceEquals(left, right) || (left is not null && left.Equals(right));

    /// <summary>
    /// Gets whether <paramref name="left"/> and <paramref name="right"/> are different types.
    /// </summary>
    public static bool operator !=(TypeSymbol? left, TypeSymbol? right) => !(left == right);
}
