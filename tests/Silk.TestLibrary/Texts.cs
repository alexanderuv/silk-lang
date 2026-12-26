namespace System;

#nullable disable
/// <summary>Members that return null, or an object without a text, and do not say so.</summary>
public static class Nulls
{
    /// <summary>Returns no object.</summary>
    public static object Object() => null;

    /// <summary>Returns no text.</summary>
    public static string Text() => null;

    /// <summary>Returns no object of a class that cannot be extended.</summary>
    public static Text.StringBuilder Builder() => null;

    /// <summary>Returns no object of a class that can be extended.</summary>
    public static Piece Piece() => null;

    /// <summary>Returns no object of a class that formats its values.</summary>
    public static Formatted Formatted() => null;

    /// <summary>Returns no object of an interface.</summary>
    public static IComparable Comparable() => null;

    /// <summary>Returns no array.</summary>
    public static int[] Array() => null;

    /// <summary>Returns an array that does not say whether its elements may be null.</summary>
    public static string[] Texts() => ["a", "b"];
}

/// <summary>A class whose <c>ToString()</c> returns null.</summary>
public class Silent
{
    /// <inheritdoc/>
    public override string ToString() => null;
}

/// <summary>A class whose default format is null.</summary>
public sealed class SilentFormat : IFormattable
{
    /// <inheritdoc/>
    public string ToString(string format, IFormatProvider provider) => null;
}

/// <summary>A struct whose <c>ToString()</c> returns null.</summary>
public struct SilentValue
{
    /// <inheritdoc/>
    public override string ToString() => null;
}
#nullable restore

/// <summary>A class that formats its values, and says what it was asked for.</summary>
public class Formatted : IFormattable
{
    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? provider)
        => $"format {format ?? "none"}, culture '{provider}'";

    /// <inheritdoc/>
    public override string ToString() => "ToString()";
}

/// <summary>A class that does not format its values, unlike one that extends it.</summary>
public class Label
{
    /// <inheritdoc/>
    public override string ToString() => "label";
}

/// <summary>A class that formats its values, unlike the one it extends.</summary>
public class FormattedLabel : Label, IFormattable
{
    /// <summary>Returns a label that formats its value.</summary>
    public static Label Create() => new FormattedLabel();

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? provider) => "formatted label";
}

/// <summary>A struct that counts how often it was turned into text, which changes it.</summary>
public struct Tally
{
    /// <summary>How often it was turned into text.</summary>
    public int Count;

    /// <inheritdoc/>
    public override string ToString() => $"{++Count}";
}

/// <summary>A struct that formats its values only through the interface, and that this changes.</summary>
public struct FormattedTally : IFormattable
{
    /// <summary>How often it was formatted.</summary>
    public int Count;

    string IFormattable.ToString(string? format, IFormatProvider? provider) => $"formatted {++Count}";
}

/// <summary>An interface that formats the values of every type that has it.</summary>
public interface IFormatsItself : IFormattable
{
    string IFormattable.ToString(string? format, IFormatProvider? provider) => $"formatted {format ?? "none"} '{provider}'";
}

/// <summary>An interface that formats a value with a member that may change it.</summary>
public interface ICountsTexts : IFormattable
{
    /// <summary>Returns the next number.</summary>
    int Next();

    string IFormattable.ToString(string? format, IFormatProvider? provider) => $"text {Next()}";
}

/// <summary>An interface whose default format is null.</summary>
public interface IFormatsNothing : IFormattable
{
    string IFormattable.ToString(string? format, IFormatProvider? provider) => null!;
}

/// <summary>A class with a text of its own that <see cref="Convert.ToString(object)"/> does not use.</summary>
public sealed class Convertible : IConvertible
{
    /// <inheritdoc/>
    public override string ToString() => "own text";

    /// <inheritdoc/>
    public string ToString(IFormatProvider? provider) => "converted";

    /// <inheritdoc/>
    public TypeCode GetTypeCode() => TypeCode.Object;

    /// <inheritdoc/>
    public bool ToBoolean(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public byte ToByte(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public char ToChar(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public DateTime ToDateTime(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public decimal ToDecimal(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public double ToDouble(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public short ToInt16(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public int ToInt32(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public long ToInt64(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public sbyte ToSByte(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public float ToSingle(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public object ToType(Type conversionType, IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public ushort ToUInt16(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public uint ToUInt32(IFormatProvider? provider) => throw new InvalidCastException();

    /// <inheritdoc/>
    public ulong ToUInt64(IFormatProvider? provider) => throw new InvalidCastException();
}
