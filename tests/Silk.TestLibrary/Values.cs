using System.Diagnostics.CodeAnalysis;

namespace System;

/// <summary>Properties that print when they are used, and one of every kind that cannot be.</summary>
public class Traced
{
    private int _value;
    private static int s_shared;

    /// <summary>Prints each read and write.</summary>
    public virtual int Value
    {
        get
        {
            Console.WriteLine($"get {_value}");
            return _value;
        }

        set
        {
            Console.WriteLine($"set {value}");
            _value = value;
        }
    }

    /// <summary>A narrow property that prints nothing.</summary>
    public byte Narrow { get; set; }

    /// <summary>A static property that prints each read and write.</summary>
    public static int Shared
    {
        get
        {
            Console.WriteLine($"get {s_shared}");
            return s_shared;
        }

        set
        {
            Console.WriteLine($"set {value}");
            s_shared = value;
        }
    }

    /// <summary>Has no getter.</summary>
    public int WriteOnly
    {
        set => Console.WriteLine($"write {value}");
    }

    /// <summary>Has a getter that is not public.</summary>
    public int HiddenGetter { private get; set; }

    /// <summary>Has a setter that is not public.</summary>
    public int HiddenSetter { get; protected set; }

    /// <summary>Is set only while the object is created.</summary>
    public int InitOnly { get; init; }

    /// <summary>Is not public.</summary>
    protected int Secret { get; set; }

    /// <summary>Another object, or null, without saying so.</summary>
#nullable disable
    public Traced Other { get; set; }
#nullable restore

    /// <summary>A struct.</summary>
    public Spot Place { get; set; }

    /// <summary>A struct that has no setter.</summary>
    public Spot FixedPlace => new(1);

    /// <summary>A struct that is set only while the object is created.</summary>
    public Spot InitPlace { get; init; }

    /// <summary>A struct whose setter is not public.</summary>
    public Spot HiddenPlace { get; private set; }

    /// <summary>A struct that holds other structs, and has no setter.</summary>
    public Line FixedLine => default;

    /// <summary>A property with a parameter.</summary>
    public int this[int index] => index;

    /// <summary>Returns a <c>ref</c>.</summary>
    public ref int Reference => ref _value;

    /// <summary>Is of a delegate type.</summary>
    public Func<int>? Function { get; set; }

    /// <summary>Is of a native-sized integer type.</summary>
    public nint Native { get; set; }

    /// <summary>Uses the private getter.</summary>
    public int ReadHidden() => HiddenGetter;

    /// <summary>Is obsolete.</summary>
    [Obsolete("Use Value.")]
    public int Old { get; set; }

    /// <summary>Has a setter that is obsolete.</summary>
    public int OldSetter
    {
        get;

        [Obsolete("Do not set it.")]
        set;
    }

    /// <summary>May still change.</summary>
    [Experimental("LIB0004")]
    public static int New { get; set; }

    /// <summary>A nested enum.</summary>
    public enum Level
    {
        /// <summary>The lowest one.</summary>
        Low = 1,

        /// <summary>The highest one.</summary>
        High = 10,
    }
}

/// <summary>A class that overrides one accessor and inherits the other.</summary>
public class HalfTraced : Traced
{
    /// <inheritdoc/>
    public override int Value
    {
        set => base.Value = value * 2;
    }

    /// <summary>A method that hides an inherited property.</summary>
    public new int Narrow() => 7;
}

/// <summary>A class with a private property that hides the inherited one only inside the class.</summary>
public class Hiding : Traced
{
    private new int Value => -1;

    /// <summary>Uses the private property.</summary>
    public int ReadHiddenValue() => Value;
}

/// <summary>A class that overrides one accessor of the property that its base class hides.</summary>
public class HalfHiding : Hiding
{
    /// <inheritdoc/>
    public override int Value
    {
        set => ((Traced)this).Narrow = (byte)value;
    }
}

/// <summary>A struct with fields and properties, which differ in whether they change it.</summary>
/// <param name="x">The value of <see cref="X"/>.</param>
public struct Spot(int x)
{
    /// <summary>A field.</summary>
    public int X = x;

    /// <summary>A read-only field.</summary>
    public readonly int Start = x;

    /// <summary>A static field.</summary>
    public static int Count;

    private static int s_last;

    /// <summary>Changes the struct.</summary>
    public int Y { get; set; }

    /// <summary>Has a setter that does not change the struct, and is marked so.</summary>
    public readonly int Last
    {
        get => s_last;
        set => s_last = value;
    }

    /// <summary>Has a getter that changes the struct, which C# metadata does not say.</summary>
    public int Ticks => ++X;

    /// <summary>Changes the struct.</summary>
    public int Move(int distance) => X += distance;

    /// <summary>Changes the struct.</summary>
    public int MoveTwice(int first, int second) => X += (first * 10) + second;
}

/// <summary>A struct that holds other structs.</summary>
public struct Line
{
    /// <summary>A field that holds a struct.</summary>
    public Spot From;

    /// <summary>A read-only field that holds a struct.</summary>
    public readonly Spot Fixed;

    /// <summary>A property that holds a struct.</summary>
    public Spot To { get; set; }

    /// <summary>A property without a setter that holds a struct.</summary>
    public readonly Spot FixedTo => default;

    /// <summary>A property that holds a struct, whose setter does not change the line.</summary>
    public readonly Spot Shared
    {
        get => default;
        set => Console.WriteLine($"share {value}");
    }
}

/// <summary>A struct that never changes, and is marked so. Its setter changes what it refers to.</summary>
/// <param name="target">The object it refers to.</param>
public readonly struct SpotReference(Fields target)
{
    /// <summary>Gets or sets a field of the object.</summary>
    public int X
    {
        get => target.Spot.X;
        set => target.Spot.X = value;
    }
}

/// <summary>A class that prints when its static constructor runs, which is once in a process.</summary>
public static class Announced
{
    /// <summary>A static field of a struct type.</summary>
    public static Spot Spot;

    static Announced() => Console.WriteLine("announced");
}

/// <summary>A class whose static constructor fails, so every use of its static fields does.</summary>
public static class Unready
{
    /// <summary>A static field of a struct type.</summary>
    public static Spot Spot;

    /// <summary>A static field of a struct type that holds other structs.</summary>
    public static Line Line;

    /// <summary>A static field of a struct type with an indexer.</summary>
    public static Cells Cells;

    static Unready() => throw new InvalidOperationException("unready");
}

/// <summary>A class with fields.</summary>
public class Fields
{
    /// <summary>A field of a class type, which does not say that it may be null.</summary>
#nullable disable
    public Fields Next;
#nullable restore

    /// <summary>A field of a struct type.</summary>
    public Spot Spot;

    /// <summary>A static field of a struct type.</summary>
    public static Spot SharedSpot;

    /// <summary>A field of a narrow type.</summary>
    public byte Narrow;

    /// <summary>A read-only field.</summary>
    public readonly string Name = "fixed";

    /// <summary>A static read-only field.</summary>
    public static readonly Spot Origin = new(3);

    /// <summary>A field that every thread sees the changes of.</summary>
    public volatile int Flag;

    /// <summary>A static field that every thread sees the changes of.</summary>
    public static volatile string SharedFlag = "off";

    /// <summary>A static field.</summary>
    public static long Total = 5;

    /// <summary>A field of a generic type.</summary>
    public List<int> Items = [];

    /// <summary>A field that is not public.</summary>
    protected int Hidden = 1;

    /// <summary>A C# <c>fixed</c> buffer.</summary>
    public unsafe struct Buffer
    {
        /// <summary>The buffer.</summary>
        public fixed int Values[4];
    }

    /// <summary>Returns the field, which is not public.</summary>
    public int ReadHidden() => Hidden;
}

/// <summary>A constant of every type.</summary>
public static class Constants
{
    /// <summary>An <c>Int8</c>.</summary>
    public const sbyte Int8 = -128;

    /// <summary>An <c>Int16</c>.</summary>
    public const short Int16 = -32768;

    /// <summary>An <c>Int</c>.</summary>
    public const int Int32 = 1_000_000;

    /// <summary>A <c>Long</c>.</summary>
    public const long Int64 = long.MinValue;

    /// <summary>A <c>UInt8</c>.</summary>
    public const byte UInt8 = 255;

    /// <summary>A <c>UInt16</c>.</summary>
    public const ushort UInt16 = 65535;

    /// <summary>A <c>UInt32</c>.</summary>
    public const uint UInt32 = uint.MaxValue;

    /// <summary>A <c>UInt64</c> that no <c>Long</c> holds.</summary>
    public const ulong UInt64 = ulong.MaxValue;

    /// <summary>A <c>Float</c>.</summary>
    public const float Single = 0.1f;

    /// <summary>A <c>Double</c>.</summary>
    public const double Double = 0.1;

    /// <summary>A <c>Bool</c>.</summary>
    public const bool Boolean = true;

    /// <summary>A <c>Char</c>.</summary>
    public const char Character = 'ñ';

    /// <summary>A <c>String</c>.</summary>
    public const string Text = "a \"text\"";

    /// <summary>No text, without saying so.</summary>
#nullable disable
    public const string NoText = null;
#nullable restore

    /// <summary>An obsolete one.</summary>
    [Obsolete]
    public const int Old = 1;
}
