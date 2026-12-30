namespace System;

/// <summary>Arrays with elements of every kind.</summary>
public static class Arrays
{
    /// <summary>Returns three numbers.</summary>
    public static int[] Numbers() => [1, 2, 3];

    /// <summary>Returns no numbers.</summary>
    public static int[] Empty() => [];

    /// <summary>Returns two numbers of a narrow type.</summary>
    public static byte[] Bytes() => [200, 201];

    /// <summary>Returns two numbers of a wide type.</summary>
    public static long[] Longs() => [1, 2];

    /// <summary>Returns two floating-point numbers.</summary>
    public static double[] Doubles() => [1.5, 2.5];

    /// <summary>Returns two characters.</summary>
    public static char[] Chars() => ['a', 'b'];

    /// <summary>Returns two flags.</summary>
    public static bool[] Flags() => [true, false];

    /// <summary>Returns two values of an enum.</summary>
    public static DayOfWeek[] Days() => [DayOfWeek.Monday, DayOfWeek.Friday];

    /// <summary>Returns two values of an enum of a narrow type.</summary>
    public static Suit[] Suits() => [Suit.Hearts, Suit.Spades];

    /// <summary>An enum of a narrow type.</summary>
    public enum Suit : byte
    {
        /// <summary>The first one.</summary>
        Hearts = 200,

        /// <summary>The second one.</summary>
        Spades = 201,
    }

    /// <summary>Returns one number of each type that the other methods do not cover.</summary>
    public static sbyte[] Int8s() => [-1];

    /// <inheritdoc cref="Int8s"/>
    public static short[] Int16s() => [-2];

    /// <inheritdoc cref="Int8s"/>
    public static ushort[] UInt16s() => [65535];

    /// <inheritdoc cref="Int8s"/>
    public static uint[] UInt32s() => [uint.MaxValue];

    /// <inheritdoc cref="Int8s"/>
    public static ulong[] UInt64s() => [ulong.MaxValue];

    /// <inheritdoc cref="Int8s"/>
    public static float[] Floats() => [0.5f];

    /// <inheritdoc cref="Int8s"/>
    public static nint[] Natives() => [-3];

    /// <inheritdoc cref="Int8s"/>
    public static nuint[] UnsignedNatives() => [3];

    /// <summary>Returns two structs.</summary>
    public static Spot[] Spots() => [new(1), new(2)];

    /// <summary>Returns two structs with a property that holds a struct.</summary>
    public static Frame[] Frames() => new Frame[2];

    /// <summary>Returns two structs with an indexer.</summary>
    public static Cells[] Cells() => new Cells[2];

    /// <summary>Returns two objects of any type.</summary>
    public static object[] Objects() => ["first", 2];

    /// <summary>Returns two texts in an array that a program knows as one of objects.</summary>
    public static object[] Covariant() => new string[] { "first", "second" };

    /// <summary>Returns two objects of a base class.</summary>
    public static Box[] Boxes() => [new("first"), new("second")];

    /// <summary>Returns two objects known by their interface.</summary>
    public static IDescribed[] Items() => [Described.Make(), Described.Make()];

    /// <summary>Returns arrays of arrays.</summary>
    public static string[][] Nested() => [["a", "b"], ["c"]];

    /// <summary>Returns an array of arrays of objects.</summary>
    public static object[][] NestedObjects() => [["a"]];

    /// <summary>Returns an array of arrays of numbers.</summary>
    public static int[][] NestedNumbers() => [[1]];

    /// <summary>Joins the elements, which shows that a program passed the array itself.</summary>
    public static string Join(int[] values) => string.Join(' ', values);

    /// <summary>Gets the type of the object that <paramref name="value"/> is.</summary>
    public static string TypeName(object value) => value.GetType().Name;
}

/// <summary>Indexers that print when they are used, and differ in their parameters.</summary>
public class Grid
{
    /// <summary>Has two parameters.</summary>
    public int this[int row, int column]
    {
        get
        {
            Console.WriteLine($"get {row},{column}");
            return (row * 10) + column;
        }

        set => Console.WriteLine($"set {row},{column} = {value}");
    }

    /// <summary>Takes a name.</summary>
    public string this[string name]
    {
        get => $"<{name}>";
        set => Console.WriteLine($"set {name} = {value}");
    }

    /// <summary>Takes a wide number.</summary>
    public string this[long key] => $"long {key}";

    /// <summary>Takes a flag, and has a value of a narrow type.</summary>
    public byte this[bool flag]
    {
        get => 250;
        set => Console.WriteLine($"set {flag} = {value}");
    }
}

/// <summary>Indexers that a program can use in only some ways, told apart by the type of their parameter.</summary>
public class Restricted
{
    /// <summary>Has no getter.</summary>
    public int this[int index]
    {
        set => Console.WriteLine($"set {index} = {value}");
    }

    /// <summary>Has a getter that is not public.</summary>
    public int this[string name]
    {
        private get => name.Length;
        set => Console.WriteLine($"set {name} = {value} after {this[name]}");
    }

    /// <summary>Has a setter that is not public.</summary>
    public int this[bool flag]
    {
        get => flag ? 1 : 0;
        protected set => Console.WriteLine($"set {flag} = {value}");
    }

    /// <summary>Is set only while the object is created.</summary>
    public int this[char character]
    {
        get => character;
        init => Console.WriteLine($"set {character} = {value}");
    }

    /// <summary>Is obsolete.</summary>
    [Obsolete("Use another one.")]
    public int this[double number]
    {
        get => (int)number;
        set => Console.WriteLine($"set = {value}");
    }

    /// <summary>Takes a delegate, which a program cannot make yet.</summary>
    public int this[Func<int> function] => function();

    /// <summary>Is not public.</summary>
    protected int this[DayOfWeek day] => (int)day;
}

/// <summary>An indexer that returns a <c>ref</c>.</summary>
public class RefIndexer
{
    private int _value;

    /// <summary>Returns a <c>ref</c>.</summary>
    public ref int this[int index] => ref _value;
}

/// <summary>An indexer whose name in metadata is not <c>Item</c>.</summary>
public class NamedIndexer
{
    /// <summary>Has another name.</summary>
    [Runtime.CompilerServices.IndexerName("Entry")]
    public int this[int index] => index * 2;
}

/// <summary>An indexer with parameters that a program can leave out.</summary>
public class OptionalIndexer
{
    /// <summary>Has a default value.</summary>
    public string this[int index, string text = "none"]
    {
        get => $"{index} {text}";
        set => Console.WriteLine($"{index} {text} = {value}");
    }

    /// <summary>Has default values that no literal has the type of.</summary>
    public int this[bool flag, DayOfWeek day = DayOfWeek.Friday, Spot spot = default, Box? box = null, nint native = 3]
    {
        get => (int)day + spot.X + (int)native + (box is null ? 100 : 0);
        set => Console.WriteLine($"{flag} {day} {spot.X} {box is null} {native} = {value}");
    }

    /// <summary>Is a C# <c>params</c> parameter, which takes an array in a subscript.</summary>
    public int this[string text, params int[] values] => text.Length + values.Length;
}

/// <summary>A base class with indexers.</summary>
public class Rows
{
    /// <summary>Is overridden.</summary>
    public virtual string this[int index]
    {
        get => $"row {index}";
        set => Console.WriteLine($"base {index} = {value}");
    }

    /// <summary>Is overridden, and takes another type.</summary>
    public virtual string this[string name]
    {
        get => $"named {name}";
        set => Console.WriteLine($"base {name} = {value}");
    }

    /// <summary>Is overridden, and takes an array.</summary>
    public virtual string this[string?[] names]
    {
        get => $"{names.Length} names";
        set => Console.WriteLine($"base {names.Length} names = {value}");
    }

    /// <summary>Is inherited.</summary>
    public string this[int first, int second] => $"rows {first} {second}";
}

/// <summary>A class that overrides one accessor of each indexer and inherits the other.</summary>
public class HalfRows : Rows
{
    /// <inheritdoc/>
    public override string this[int index]
    {
        set => Console.WriteLine($"derived {index} = {value}");
    }

    /// <inheritdoc/>
    public override string this[string name] => $"derived {name}";

    /// <inheritdoc/>
    public override string this[string?[] names] => $"derived {names.Length} names";
}

/// <summary>An interface with an indexer.</summary>
public interface IRow
{
    /// <summary>Gets an element.</summary>
    int this[int index] { get; }
}

/// <summary>An interface that inherits an indexer.</summary>
public interface IWideRow : IRow;

/// <summary>Makes an object known by its interface.</summary>
public static class RowMaker
{
    private sealed class Row : IWideRow
    {
        public int this[int index] => index * 3;
    }

    /// <summary>Makes one.</summary>
    public static IWideRow Make() => new Row();
}

/// <summary>A struct whose indexer changes it.</summary>
public struct Cells
{
    private int _first;
    private int _second;

    /// <summary>Gets or sets a number.</summary>
    public int this[int index]
    {
        readonly get => index == 0 ? _first : _second;
        set
        {
            if (index == 0)
                _first = value;
            else
                _second = value;
        }
    }
}

/// <summary>A struct whose indexer changes only the array it refers to, and is marked so.</summary>
/// <param name="values">The array.</param>
public readonly struct Segment(int[] values)
{
    /// <summary>Gets or sets an element.</summary>
    public int this[int index]
    {
        get => values[index];
        set => values[index] = value;
    }
}

/// <summary>Indexers and members that hold structs.</summary>
public class SpotIndexer
{
    /// <summary>Is a struct that can be assigned.</summary>
    public Spot this[int index]
    {
        get => new(index);
        set => Console.WriteLine($"set {index} = {value.X}");
    }

    /// <summary>Is a struct that cannot be assigned.</summary>
    public Spot this[string name] => new(name.Length);

    /// <summary>Is a struct with an indexer.</summary>
    public Cells Cells { get; set; }

    /// <summary>A field that holds a struct with an indexer.</summary>
    public Cells CellsField;
}

/// <summary>An indexer of a struct with a property that holds another.</summary>
public class AreaIndexer
{
    /// <summary>Can be assigned.</summary>
    public Area this[int index]
    {
        get => new() { X = index };
        set => Console.WriteLine($"set {index} = {value}");
    }
}

/// <summary>A class whose members can only be assigned, or must not be used.</summary>
public class Sink
{
    /// <summary>Has no getter.</summary>
    public int this[int index]
    {
        set => Console.WriteLine($"set {index} = {value}");
    }

    /// <summary>Must not be used.</summary>
    [Obsolete("Gone.", error: true)]
    public int Level { get; set; }

    /// <summary>Must not be used.</summary>
    [Obsolete("Gone.", error: true)]
    public void Drain() => Console.WriteLine("drain");

    /// <summary>Must not be used without an argument.</summary>
    [Obsolete("Gone.", error: true)]
    public void Fill() => Console.WriteLine("fill");

    /// <summary>Can be used.</summary>
    public void Fill(int amount) => Console.WriteLine($"fill {amount}");
}

/// <summary>A class without an indexer.</summary>
public class NotIndexed
{
    /// <summary>A property without parameters that has the usual name of an indexer.</summary>
    public int Item { get; set; } = 4;
}

/// <summary>An interface whose members change what they belong to.</summary>
public interface ILedger
{
    /// <summary>Gets or sets a cell.</summary>
    string this[int index] { get; set; }

    /// <summary>The area.</summary>
    Area Area { get; set; }

    /// <summary>Gets the number of uses.</summary>
    int Uses { get; }

    /// <summary>Uses it.</summary>
    int Use();

    /// <summary>Uses it twice.</summary>
    int UseTwice() => Use() + Use();

    /// <summary>Sets the number of uses.</summary>
    int Start { set; }

    /// <summary>Describes it.</summary>
    object Describe() => "of the interface";
}

/// <summary>A struct that implements it, with public members like those that only the interface has.</summary>
public struct Ledger : ILedger
{
    private string _cell;

    /// <inheritdoc/>
    public string this[int index] { readonly get => $"{_cell}{index}"; set => _cell = value; }

    /// <inheritdoc/>
    public Area Area { get; set; }

    /// <inheritdoc/>
    public int Uses { get; set; }

    /// <inheritdoc/>
    public int Use() => ++Uses;

    int ILedger.Use() => UseOnce();

    private int UseOnce() => Use();

    /// <summary>Is not the one of the interface.</summary>
    public int UseTwice() => Uses += 100;

    int ILedger.UseTwice() => Uses += 2;

    /// <summary>Counts as a use when it is read, which the interface cannot do.</summary>
    public int Start { get => ++Uses; set => Uses = value; }

    /// <summary>Is not the one of the interface, because it returns another type.</summary>
    public string Describe() => $"use {++Uses}";

    /// <summary>Hides the one of <see cref="object"/>.</summary>
    public new string ToString() => $"text {++Uses}";
}

/// <summary>An interface with a method like one of <see cref="object"/>.</summary>
public interface ICaption
{
    /// <summary>Gets the text.</summary>
    string ToString();
}

/// <summary>A struct whose method is the one of the interface, and hides the one of <see cref="object"/>.</summary>
public struct Caption : ICaption
{
    private int _count;

    /// <inheritdoc/>
    public new string ToString() => $"label {++_count}";
}
