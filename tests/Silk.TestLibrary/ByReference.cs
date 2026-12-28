using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace System;

/// <summary>Methods and members that take variables.</summary>
public class ByReference
{
    /// <summary>A field.</summary>
    public int Field = 1;

    /// <summary>A static field.</summary>
    public static int Shared = 2;

    /// <summary>A static field of a struct type.</summary>
    public static Spot SharedSpot;

    /// <summary>A field of a class type.</summary>
    public string Text = "text";

    /// <summary>A read-only field.</summary>
    public readonly int Fixed = 3;

    /// <summary>A constant.</summary>
    public const int Constant = 4;

    /// <summary>A field that every thread sees the changes of.</summary>
    public volatile int Volatile = 5;

    /// <summary>A property.</summary>
    public int Property { get; set; } = 6;

    /// <summary>A property without a getter.</summary>
    public int WriteOnly { set => Field = value; }

    /// <summary>A property that may be null.</summary>
    public string? Nickname { get; set; }

    /// <summary>A field that may be null.</summary>
    public string? Alias;

    /// <summary>A field that is obsolete.</summary>
    [Obsolete("Use Field.")]
    public int Old;

    /// <summary>An indexer.</summary>
    public int this[int index] { get => index; set => Field = value; }

    /// <summary>An indexer without a getter.</summary>
    public int this[string name] { set => Field = value + name.Length; }

    /// <summary>Creates one.</summary>
    public ByReference()
    {
    }

    /// <summary>Makes an exception.</summary>
    public static void MakeException(out Exception made) => made = new Exception();

    /// <summary>Changes a variable in a constructor.</summary>
    public ByReference(ref int value, out string text)
    {
        Field = value++;
        text = "created";
    }

    /// <summary>Returns no object, without saying so.</summary>
    public static ByReference Missing() => null!;

    /// <summary>Changes and returns a number.</summary>
    public static int Add(ref int value, int amount) => value += amount;

    /// <summary>Changes a number that is marshalled both ways.</summary>
    public static void Marshalled([In, Out] ref int value) => value++;

    /// <summary>Changes a number that the caller cannot leave out.</summary>
    public static void Optional([Optional] ref int value) => value++;

    /// <summary>Assigns a number.</summary>
    public static bool Get(out int value, int result = 7)
    {
        value = result;
        return true;
    }

    /// <summary>Assigns two numbers.</summary>
    public static void GetBoth(out int first, out int second) => (first, second) = (1, 2);

    /// <summary>Changes a number and throws.</summary>
    public static void Fail(ref int value) => throw new InvalidOperationException($"{++value}");

    /// <summary>Assigns three numbers.</summary>
    public static void GetThree(out int first, out int second, out int third) => (first, second, third) = (1, 2, 3);

    /// <summary>Assigns eight numbers.</summary>
    public static void GetEight(
        out int first, out int second, out int third, out int fourth, out int fifth, out int sixth, out int seventh, out int eighth)
        => (first, second, third, fourth, fifth, sixth, seventh, eighth) = (1, 2, 3, 4, 5, 6, 7, 8);

    /// <summary>Changes three numbers.</summary>
    public static int Three(ref int first, ref int second, ref int third) => ++first + ++second + ++third;

    /// <summary>Exchanges two numbers.</summary>
    public static void Swap(ref int first, ref int second) => (first, second) = (second, first);

    /// <summary>Exchanges a number and a text for others.</summary>
    public static string Mixed(ref int number, string middle, ref string text)
    {
        var before = $"{number} {middle} {text}";
        (number, text) = (number * 10, $"{text}!");
        return before;
    }

    /// <summary>Changes a number after reading another.</summary>
    public virtual string Pair(int value, ref int variable) => $"{value} {variable++}";

    /// <summary>Changes the field and returns 0.</summary>
    public int Change() => 0 * ++Field;

    /// <summary>Changes a struct.</summary>
    public static void Move(ref Spot spot, int distance) => spot.X += distance;

    /// <summary>Assigns a struct.</summary>
    public static void Place(out Spot spot) => spot = new Spot(9);

    /// <summary>Assigns an object.</summary>
    public static void Make(out object value) => value = "made";

    /// <summary>Assigns an array.</summary>
    public static void Split(string text, out string[] parts) => parts = text.Split(' ');

    /// <summary>Assigns an array of numbers.</summary>
    public static void Count(out int[] numbers) => numbers = [9, 8];

    /// <summary>Assigns an array that may hold nulls.</summary>
    public static void SplitSome(out string?[] parts) => parts = ["a", null];

    /// <summary>Assigns values of types that are stored in fewer than 32 bits.</summary>
    public static void Narrow(out byte number, out char letter, out bool flag, out DayOfWeek day)
        => (number, letter, flag, day) = (200, 'c', true, DayOfWeek.Friday);

    /// <summary>One overload takes a value.</summary>
    public static string Choose(int value) => $"value {value}";

    /// <summary>One takes a variable.</summary>
    public static string Choose(ref int value) => $"ref {value++}";

    /// <summary>One takes a variable of another type.</summary>
    public static string Choose(ref long value) => $"ref long {value++}";

    /// <summary>Changes a number.</summary>
    public static string Either(ref int value) => $"ref {value++}";

    /// <summary>Takes a number of the same type by value.</summary>
    public static int Either(int value) => value;

    /// <summary>Is as close as the other for a text, so that a call with one is ambiguous.</summary>
    public static string Tied(out int value, IComparable other)
    {
        value = 1;
        return $"comparable {other}";
    }

    /// <summary>The other one.</summary>
    public static string Tied(out int value, IConvertible other)
    {
        value = 2;
        return $"convertible {other}";
    }

    /// <summary>May assign null.</summary>
    public static bool Find(string name, out string? found)
    {
        found = null;
        return false;
    }

    /// <summary>May assign null, although its type does not say so.</summary>
    public static void FindMaybe([MaybeNull] out string found) => found = null;

    /// <summary>May assign null when it returns false.</summary>
    public static bool FindWhen([MaybeNullWhen(false)] out string found)
    {
        found = null;
        return false;
    }

    /// <summary>May change a text to null.</summary>
    public static void Clear(ref string? text) => text = null;

    /// <summary>May assign null when it returns false, but not here: the value is of a value type.</summary>
    public static bool FindNumber([MaybeNullWhen(false)] out int found)
    {
        found = 5;
        return true;
    }

    /// <summary>Assigns a value that may have none.</summary>
    public static void FindNullable(out int? found) => found = null;

    /// <summary>Assigns a value of a type parameter.</summary>
    public static void FindAny<T>(out T? found) => found = default;

#nullable disable
    /// <summary>Assigns null without saying so.</summary>
    public static void Forget(ref string text) => text = null;

    /// <summary>Assigns an array that holds null without saying so.</summary>
    public static void Gather(out string[] parts) => parts = ["a", null];
#nullable restore
}
