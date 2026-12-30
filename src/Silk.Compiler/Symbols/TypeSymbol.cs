using System.Diagnostics;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A type, in Silk's own terms. Constructed, nullable, function and array types are equal when their parts are, and
/// every other type is equal only to itself.
/// </summary>
internal abstract class TypeSymbol : Symbol, IEquatable<TypeSymbol>
{
    /// <summary>The root type, <c>System.Object</c>: every value converts to it.</summary>
    public static readonly PrimitiveTypeSymbol Any = new(SpecialType.Any, ToStringConversion.OwnMethod, NumericKind.None, 0);

    public static readonly PrimitiveTypeSymbol Int8 = new(SpecialType.Int8, ToStringConversion.InvariantCulture, NumericKind.SignedInteger, 8);

    public static readonly PrimitiveTypeSymbol Int16 = new(SpecialType.Int16, ToStringConversion.InvariantCulture, NumericKind.SignedInteger, 16);

    public static readonly PrimitiveTypeSymbol Int = new(SpecialType.Int, ToStringConversion.InvariantCulture, NumericKind.SignedInteger, 32, "Int32");

    public static readonly PrimitiveTypeSymbol Long = new(SpecialType.Long, ToStringConversion.InvariantCulture, NumericKind.SignedInteger, 64, "Int64");

    public static readonly PrimitiveTypeSymbol UInt8 = new(SpecialType.UInt8, ToStringConversion.InvariantCulture, NumericKind.UnsignedInteger, 8, "Byte");

    public static readonly PrimitiveTypeSymbol UInt16 = new(SpecialType.UInt16, ToStringConversion.InvariantCulture, NumericKind.UnsignedInteger, 16);

    public static readonly PrimitiveTypeSymbol UInt32 = new(SpecialType.UInt32, ToStringConversion.InvariantCulture, NumericKind.UnsignedInteger, 32);

    public static readonly PrimitiveTypeSymbol UInt64 = new(SpecialType.UInt64, ToStringConversion.InvariantCulture, NumericKind.UnsignedInteger, 64);

    /// <summary>
    /// The type <c>System.IntPtr</c>. It is not numeric: it has no literals and no implicit numeric conversions.
    /// </summary>
    public static readonly PrimitiveTypeSymbol NInt = new(SpecialType.NInt, ToStringConversion.NativeInteger, NumericKind.None, 0);

    /// <summary>The type <c>System.UIntPtr</c>, which is not numeric, like <see cref="NInt"/>.</summary>
    public static readonly PrimitiveTypeSymbol NUInt = new(SpecialType.NUInt, ToStringConversion.NativeInteger, NumericKind.None, 0);

    public static readonly PrimitiveTypeSymbol Float = new(SpecialType.Float, ToStringConversion.InvariantCulture, NumericKind.FloatingPoint, 32);

    public static readonly PrimitiveTypeSymbol Double = new(SpecialType.Double, ToStringConversion.InvariantCulture, NumericKind.FloatingPoint, 64);

    /// <summary>A UTF-16 code unit. It is not numeric: it can be compared, but has no arithmetic.</summary>
    public static readonly PrimitiveTypeSymbol Char = new(SpecialType.Char, ToStringConversion.InvariantCulture, NumericKind.None, 0);

    public static readonly PrimitiveTypeSymbol String = new(SpecialType.String, ToStringConversion.Identity, NumericKind.None, 0);

    public static readonly PrimitiveTypeSymbol Bool = new(SpecialType.Bool, ToStringConversion.BoolKeyword, NumericKind.None, 0);

    /// <summary>The type of what has no value, <c>void</c> in .NET.</summary>
    public static readonly PrimitiveTypeSymbol Unit = new(SpecialType.Unit, ToStringConversion.None, NumericKind.None, 0);

    /// <summary>
    /// The type of an expression that never completes, such as <c>return</c>. It converts to every type, and a program
    /// can write it only as a return type.
    /// </summary>
    public static readonly PrimitiveTypeSymbol Nothing = new(SpecialType.Nothing, ToStringConversion.None, NumericKind.None, 0);

    /// <summary>
    /// The type <c>Nothing?</c> of <c>null</c> where nothing gives it another one. It converts to every nullable type
    /// and to no other, and no variable has it.
    /// </summary>
    public static readonly NullableTypeSymbol Null = new(Nothing);

    public static readonly ErrorTypeSymbol Error = new();

    /// <summary>
    /// Gets the types that the global scope declares. It leaves out <see cref="Nothing"/>, which only a return type can
    /// name.
    /// </summary>
    public static IReadOnlyList<PrimitiveTypeSymbol> BuiltInTypes { get; } =
    [
        Any, Int8, Int16, Int, Long, UInt8, UInt16, UInt32, UInt64, NInt, NUInt, Float, Double, Char, String, Bool, Unit,
    ];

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

    public virtual ToStringConversion ToStringConversion => HasValue ? ToStringConversion.OwnMethod : ToStringConversion.None;

    public virtual NumericKind NumericKind => NumericKind.None;

    /// <summary>Gets the size of a numeric type in bits, or 0 for any other type.</summary>
    public virtual int BitWidth => 0;

    /// <summary>Gets whether an expression of this type has a value.</summary>
    public virtual bool HasValue => true;

    public virtual bool IsValueType => false;

    public virtual bool IsInterface => false;

    public virtual bool IsEnum => false;

    /// <summary>Gets this type without its <c>?</c>.</summary>
    public TypeSymbol NonNullable => this is NullableTypeSymbol { UnderlyingType: var underlying } ? underlying : this;

    /// <summary>
    /// Gets the type of the elements of an array, also of one of arrays, or this type itself, without its <c>?</c>.
    /// </summary>
    public TypeSymbol WithoutArrays => NonNullable is ArrayTypeSymbol array ? array.ElementType.WithoutArrays : NonNullable;

    /// <summary>
    /// Gets whether a value of this type is a reference that may be null, which a value type with <c>?</c> is not.
    /// </summary>
    public bool MayBeNullReference => this is NullableTypeSymbol { IsValueType: false };

    /// <summary>
    /// Gets whether a value of this type is never a null reference. For the error type, both this and
    /// <see cref="MayBeNullReference"/> are <see langword="false"/>.
    /// </summary>
    public bool IsNeverNullReference => !MayBeNullReference && this != Error;

    /// <summary>
    /// Gets the type that .NET has for this one. A nullable reference type is the same type there as the one without
    /// <c>?</c>.
    /// </summary>
    public TypeSymbol DotNetType => IsValueType ? this : this == Nothing ? Unit : NonNullable;

    /// <summary>
    /// Gets the <see cref="DotNetType"/> without what an array says about null for its elements, which the runtime does
    /// not know either.
    /// </summary>
    public TypeSymbol WithoutNulls => DotNetType is ArrayTypeSymbol array ? array.WithoutNullability : DotNetType;

    public bool IsNumeric => NumericKind is not NumericKind.None;

    public bool IsInteger => NumericKind is NumericKind.SignedInteger or NumericKind.UnsignedInteger;

    /// <summary>Gets whether this is an 8- or 16-bit integer type, which arithmetic promotes to <c>Int</c>.</summary>
    public bool IsNarrowInteger => IsInteger && BitWidth < 32;

    /// <summary>Gets the smallest and the largest value of this integer type.</summary>
    public (Int128 Min, Int128 Max) IntegerRange => NumericKind switch
    {
        NumericKind.SignedInteger => (-(Int128.One << (BitWidth - 1)), (Int128.One << (BitWidth - 1)) - 1),
        NumericKind.UnsignedInteger => (0, (Int128.One << BitWidth) - 1),
        _ => throw new InvalidOperationException($"'{Name}' is not an integer type."),
    };

    /// <summary>Gets whether this is an integer type that has the value.</summary>
    public bool CanRepresent(Int128 value) => IsInteger && IntegerRange is var (min, max) && value >= min && value <= max;

    public abstract bool Equals(TypeSymbol? other);

    public sealed override bool Equals(object? obj) => obj is TypeSymbol other && Equals(other);

    public abstract override int GetHashCode();

    public sealed override string ToString() => Name;

    public static bool operator ==(TypeSymbol? left, TypeSymbol? right)
        => ReferenceEquals(left, right) || (left is not null && left.Equals(right));

    public static bool operator !=(TypeSymbol? left, TypeSymbol? right) => !(left == right);
}
