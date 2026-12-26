using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System;

/// <summary>Methods with a default value of every kind.</summary>
public static class Optional
{
    /// <summary>Has one of every primitive type.</summary>
    public static string Numbers(
        sbyte int8 = -8,
        short int16 = -16,
        int int32 = -32,
        long int64 = long.MinValue,
        byte uint8 = 255,
        ushort uint16 = 65535,
        uint uint32 = uint.MaxValue,
        ulong uint64 = ulong.MaxValue,
        nint native = -5,
        nuint unsignedNative = 5)
        => FormattableString.Invariant($"{int8} {int16} {int32} {int64} {uint8} {uint16} {uint32} {uint64} {native} {unsignedNative}");

    /// <summary>Has one of every other primitive type.</summary>
    public static string Values(float single = 0.5f, double number = 0.1, bool flag = true, char character = 'ñ', string text = "a \"text\"")
        => FormattableString.Invariant($"{single} {number} {flag} {character} {text}");

    /// <summary>Has <see langword="null"/> for a string, an object, an array and an interface.</summary>
    public static string Nulls(string? text = null, Box? box = null, int[]? values = null, object? any = null, IDescribed? item = null)
        => $"{text is null} {box is null} {values is null} {any is null} {item is null}";

    /// <summary>Has values of enums.</summary>
    public static string Enums(DayOfWeek day = DayOfWeek.Friday, Traced.Level level = Traced.Level.High, Large large = Large.Most) => $"{day} {level} {large}";

    /// <summary>An enum whose values need 64 bits.</summary>
    public enum Large : ulong
    {
        /// <summary>The largest one.</summary>
        Most = ulong.MaxValue,
    }

    /// <summary>Has a <c>Decimal</c>.</summary>
    public static string Decimals(decimal amount = -12345678901234567890.12345m, decimal zero = 0m)
        => FormattableString.Invariant($"{amount} {zero}");

    /// <summary>Has the zero value of structs.</summary>
    public static string Structs(Guid id = default, Spot spot = default, DayOfWeek day = default) => $"{id} {spot.X} {day}";

    /// <summary>Has a date, which C# writes as an attribute.</summary>
    public static string Date([Optional, DateTimeConstant(638_000_000_000_000_000)] DateTime date)
        => date.ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture);

    /// <summary>Has parameters that may be omitted, without a value for them.</summary>
    public static string NoValue([Optional] int number, [Optional] string? text, [Optional] Guid id) => $"{number} {text is null} {id}";

    /// <summary>Has a boxed value.</summary>
    public static string Boxed([Optional, DefaultParameterValue(5)] object value) => $"{value} {value.GetType().Name}";

    /// <summary>Has defaults that C# writes as they are, not in the type of the parameter.</summary>
    public static string Converted(
        [Optional, DefaultParameterValue("x")] IComparable comparable,
        [Optional, DefaultParameterValue(5)] ValueType value,
        [Optional, DefaultParameterValue(5)] long int64,
        [Optional, DefaultParameterValue((byte)5)] int int32,
        [Optional, DefaultParameterValue('a')] int character,
        [Optional, DefaultParameterValue(16777217)] float single,
        [Optional, DefaultParameterValue(1.5f)] double number,
        [Optional, DefaultParameterValue(5)] decimal amount,
        [Optional, DefaultParameterValue(ulong.MaxValue)] decimal large,
        [Optional, DefaultParameterValue((sbyte)-5)] nint native,
        [Optional, DefaultParameterValue(Arrays.Suit.Spades)] Arrays.Suit suit)
        => FormattableString.Invariant($"{comparable} {value} {int64} {int32} {character} {single} {number} {amount} {large} {native} {(int)suit}");

    /// <summary>Has defaults between the parameters that need an argument by name.</summary>
    public static string Between(int first = 1, decimal second = 2.5m, int third = 3, DayOfWeek fourth = DayOfWeek.Friday)
        => FormattableString.Invariant($"{first} {second} {third} {fourth}");

    /// <summary>An overload without the optional parameter.</summary>
    public static string Pick(int value) => $"one {value}";

    /// <summary>An overload that fits a call of the other one too.</summary>
    public static string Pick(int value, int other = 2) => $"two {value} {other}";
}

/// <summary>A class with optional arguments in its constructor and methods.</summary>
/// <param name="size">A number.</param>
/// <param name="name">A text.</param>
public class OptionalBox(int size = 7, string name = "box")
{
    /// <summary>Joins an argument to the text.</summary>
    public string Describe(string suffix = "!") => $"{name} {size}{suffix}";
}

/// <summary>A struct with an optional argument in its constructor.</summary>
/// <param name="first">A number.</param>
/// <param name="second">A number that can be omitted.</param>
public readonly struct OptionalSpot(int first, int second = 9)
{
    /// <summary>Adds the numbers.</summary>
    public int Sum() => first + second;
}

/// <summary>A base class whose constructor asks for information about its caller.</summary>
public class CallerInfoBase
{
    /// <summary>Is told the line and the member of the call, and what its first argument is written as.</summary>
    public CallerInfoBase(
        int value = 5, [CallerLineNumber] int line = 0, [CallerMemberName] string member = "none", [CallerArgumentExpression(nameof(value))] string text = "no text")
        => Text = $"{value} {line} {member} [{text}]";

    /// <summary>Gets what the constructor was told.</summary>
    public string Text { get; }
}

/// <summary>Methods that ask for information about their caller.</summary>
public class CallerInfo
{
    /// <summary>Is told the line of the call.</summary>
    /// <param name="line">The line.</param>
    public CallerInfo([CallerLineNumber] int line = 0) => Line = line;

    /// <summary>Gets the line the object was created at.</summary>
    public int Line { get; }

    /// <summary>Is told the line and the name of the member that has the call.</summary>
    public static string Where([CallerMemberName] string member = "", [CallerLineNumber] int line = 0) => $"{member} {line}";

    /// <summary>Is told the file of the call.</summary>
    public static string File([CallerFilePath] string file = "unknown") => file;

    /// <summary>Is told what the arguments are written as.</summary>
    public static string Text(
        int value,
        int other = 2,
        [CallerArgumentExpression(nameof(value))] string text = "none",
        [CallerArgumentExpression(nameof(other))] string otherText = "none")
        => $"[{text}] [{otherText}] {value} {other}";

    /// <summary>Names a parameter that is not there.</summary>
#pragma warning disable CS8963 // The attribute has no effect, which is what is tested.
    public static string Unknown(int value, [CallerArgumentExpression("missing")] string text = "none") => $"{value} {text}";
#pragma warning restore CS8963

    /// <summary>Has parameters of other types than the information.</summary>
    public static string Converted([CallerLineNumber] long line = 0, [CallerLineNumber] object? boxed = null, [CallerMemberName] object? member = null,
        [CallerLineNumber] decimal amount = -1, [CallerLineNumber] double number = -1, [CallerLineNumber] IComparable? comparable = null)
        => FormattableString.Invariant($"{line} {boxed?.GetType().Name} {member} {amount} {number} {comparable}");

    /// <summary>Is an indexer that is told the line of the call.</summary>
    public int this[string text, [CallerLineNumber] int line = 0] => text.Length + line;
}
