using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace System;

/// <summary>A class with overloads for any object and for a number that may be null, which is more specific.</summary>
public class Assessor
{
    /// <summary>Can be overridden.</summary>
    public virtual string Mark(object value) => $"object {value}";

    /// <summary>Can be overridden too.</summary>
    public virtual string Mark(int? value) => $"int? {value}";
}

/// <summary>An interface with such overloads.</summary>
public interface IAssessor
{
    /// <summary>Must be implemented.</summary>
    string Mark(object value);

    /// <summary>Has a body.</summary>
    string Mark(int? value) => $"default int? {value}";
}

/// <summary>Members that differ in what they say about null.</summary>
public class Person
{
    /// <summary>A field that may be null.</summary>
    public string? Alias;

    /// <summary>A field that is not null.</summary>
    public string Title = "Dr";

    /// <summary>A field whose type does not say that it may be null.</summary>
    [MaybeNull]
    public string Motto;

    /// <summary>A field whose type says that it may be null, but that is not.</summary>
    [NotNull]
    public string? Country = "UK";

    /// <summary>A field of a value type, which is never null.</summary>
    [MaybeNull]
    public int Score = 7;

    /// <summary>A constant that may be null, although it is not.</summary>
    public const string? Species = "human";

    /// <summary>A property that may be null.</summary>
    public string? Nickname { get; set; }

    /// <summary>A static property that may be null.</summary>
    public static Person? Current { get; set; }

    /// <summary>A property that gives no null, but can be assigned one.</summary>
    [AllowNull]
    public string Name { get => field ?? "unnamed"; set; } = "Ada";

    /// <summary>A property whose type does not say that it may be null.</summary>
    [MaybeNull]
    public string Email => null;

    /// <summary>A property whose type says that it may be null, but that is not.</summary>
    [NotNull]
    public string? Phone => "555";

    /// <summary>A property of a value type.</summary>
    public int Age { get; set; } = 36;

    /// <summary>A property of a value type that may be null.</summary>
    public int? Height { get; set; }

    /// <summary>A field of a value type that may be null.</summary>
    public DayOfWeek? Birthday;

    /// <summary>An array whose elements may be null.</summary>
    public int?[] Marks { get; } = [1, null];

    /// <summary>Has parameters of value types that may be null, with every kind of default value.</summary>
    public static string Measure(int? count = null, byte? size = 5, DayOfWeek? day = DayOfWeek.Friday, decimal? price = 1.5m, [CallerLineNumber] int? line = null)
        => FormattableString.Invariant($"{count?.ToString() ?? "none"} {size} {day} {price} {line}");

    /// <summary>Takes a number that may be null.</summary>
    public static string Rate(int? points) => $"{points ?? 0} points";

    /// <summary>Takes a text that may be null.</summary>
    public static string Rate(string? text) => $"{text}";

    /// <summary>Takes any object.</summary>
    public static string Grade(object value) => $"object {value}";

    /// <summary>Takes a number that may be null, which is more specific.</summary>
    public static string Grade(long? value) => $"long? {value}";

    /// <summary>Has parameters that the next one has in the other order.</summary>
    public static string Pair(int? count, string text) => $"{count} {text}";

    /// <summary>Can take null, but no text for the number.</summary>
    public static string Pair(string text, int? count) => $"{text} {count}";

    /// <summary>Takes a reference to a value that may be null.</summary>
    public static string Weigh(in long? weight) => $"{weight?.ToString() ?? "none"}";

    /// <summary>Returns another object, or null, and prints that it ran.</summary>
    public Person? Find(string name)
    {
        Console.WriteLine($"find {name}");
        return name == Name ? this : null;
    }

    /// <summary>Returns an object, although its type says that it may be null.</summary>
    [return: NotNull]
    public Person? Self() => this;

    /// <summary>May return null, although its type does not say so.</summary>
    [return: MaybeNull]
    public Person Friend() => null;

    /// <summary>Returns an array that may be null.</summary>
    public string[]? Lines() => null;

    /// <summary>Returns an array that is not null, but that may hold nulls.</summary>
    public string?[] Parts() => ["a", null];

    /// <summary>A property that holds an array that may hold nulls.</summary>
    public string?[] Nicknames { get; set; } = ["Countess", null];

    /// <summary>A field that holds an array that may hold nulls.</summary>
    public string?[] Aliases = ["Lovelace", null];

    /// <summary>A property that holds an array without nulls.</summary>
    public string[] Names { get; set; } = ["Ada"];

    /// <summary>A field that holds an array without nulls.</summary>
    public string[] Titles = ["Dr"];

    /// <summary>Returns an array of arrays, of which only the innermost elements may be null.</summary>
    public string?[][] Rows() => [["a", null]];

    /// <summary>Returns an array of arrays that may be null, whose elements are not.</summary>
    public string[]?[] Pages() => [["a"], null];

    /// <summary>Counts the arrays of an array of arrays that may hold nulls.</summary>
    public static int CountRows(string?[][] rows) => rows.Length;

    /// <summary>Creates a person.</summary>
    public Person() { }

    /// <summary>Creates a person whose nicknames are in an array that may hold nulls.</summary>
    public Person(string?[] nicknames) => Nicknames = nicknames;

    /// <summary>An indexer that takes an array that may hold nulls.</summary>
    public int this[string?[] names] => names.Length;

    /// <summary>Counts the elements of an array that may hold nulls.</summary>
    public static int Count(string?[] values) => values.Length;

    /// <summary>Says which overload was chosen for an array.</summary>
    public static string Choose(string?[] values) => "array";

    /// <summary>Says which overload was chosen for an object.</summary>
    public static string Choose(object value) => "object";

    /// <summary>Counts the elements of an array that holds no nulls.</summary>
    public static int CountAll(string[] values) => values.Length;

    /// <summary>An indexer that may be null.</summary>
    public string? this[int index]
    {
        get => index == 0 ? "first" : null;
        set => Console.WriteLine($"set {index} = {value}");
    }

    /// <summary>An indexer that is not null.</summary>
    public string this[string key] => key;

    /// <summary>An indexer whose type does not say that it may be null.</summary>
    [MaybeNull]
    public string this[bool flag] => null;

    /// <summary>Has parameters that may be null, with default values.</summary>
    public static string Greet(string? name = null, string? greeting = "Hello") => $"{greeting ?? "-"} {name ?? "stranger"}";

    /// <summary>Can take null, but not for the object.</summary>
    public static string Mix(int? first, object second) => $"{first} object {second}";

    /// <summary>Has the parameters of the other one in the other order.</summary>
    public static string Mix(object first, int? second) => $"object {first} {second}";

    /// <summary>Can take null for both.</summary>
    public static string Blend(int? first, object? second) => $"{first} object? {second}";

    /// <summary>Has the parameters of the other one in the other order.</summary>
    public static string Blend(object? first, int? second) => $"object? {first} {second}";

    /// <summary>Counts the elements of an array that may be null, and may hold nulls.</summary>
    public static string CountAny(string?[]? values) => $"{values?.Length.ToString(Globalization.CultureInfo.InvariantCulture) ?? "none"}";

    /// <summary>Takes any object, or null.</summary>
    public static string Describe(object? value) => value is null ? "null" : $"{value.GetType().Name} {value}";

    /// <summary>Takes a text, or null.</summary>
    public static int LengthOf(string? text) => text?.Length ?? -1;

    /// <inheritdoc/>
    public override string? ToString() => Name;

    /// <summary>Hides the method of <see cref="object"/>, and says that it may return null.</summary>
    public new Type? GetType() => typeof(Person);
}

/// <summary>Methods that return constructed types and arrays, for which the metadata has one annotation for each type in them.</summary>
public static class Annotated
{
    /// <summary>An optional dictionary.</summary>
    public static Dictionary<string, int?>? Counts() => null;

    /// <summary>A value type with annotations of its own.</summary>
    public static KeyValuePair<string, string?> Pair() => default;

    /// <summary>An optional value type.</summary>
    public static KeyValuePair<string?, string>? MaybePair() => default;

    /// <summary>Types inside of types.</summary>
    public static Dictionary<string, List<(int, string?)>?> Nested() => [];

    /// <summary>An array in a constructed type in an array.</summary>
    public static List<string?[]>[]? Lists() => null;

    /// <summary>An array of two dimensions.</summary>
    public static string?[,]? Grid() => null;

    /// <summary>Only types that may be null.</summary>
    public static List<string?>? AllMayBeNull() => null;

    /// <summary>Only types that are not null.</summary>
    public static List<string[]> NoneMayBeNull() => [];

    /// <summary>Pointers to value types, and to functions with types of their own.</summary>
    public static unsafe Dictionary<int*[], Dictionary<delegate*<string, string?, int, object>[], string?>> Pointers() => [];

    /// <summary>A type parameter.</summary>
    public static T? Any<T>(T? value) => value;
}

#nullable disable
/// <summary>Members that say nothing about null.</summary>
public class Legacy
{
    /// <summary>A field that is null.</summary>
    public string Field;

    /// <summary>A constant that is not null.</summary>
    public const string Greeting = "hello";

    /// <summary>A constant that is null.</summary>
    public const string Blank = null;

    /// <summary>A property that is null.</summary>
    public Legacy Next { get; set; }

    /// <summary>May return null, and is the only member that says so.</summary>
    [return: MaybeNull]
    public static string Marked() => null;

    /// <summary>Returns no text.</summary>
    public static string Nothing() => null;

    /// <summary>Returns a text.</summary>
    public static string Something() => "something";

    /// <summary>Returns its argument.</summary>
    public static object Same(object value) => value;

    /// <summary>Takes a text, or null.</summary>
    public static bool IsNull(string text) => text is null;

    /// <summary>Returns an array that holds a null.</summary>
    public static string[] Items() => ["a", null];

    /// <summary>A property that holds an array.</summary>
    public string[] Names { get; set; }

    /// <summary>A field that holds an array.</summary>
    public string[] Titles;

    /// <summary>An indexer that gives an array.</summary>
    public string[] this[string key]
    {
        get => Names;
        set => Names = value;
    }

    /// <summary>Returns an array of arrays.</summary>
    public static string[][] Rows() => [["a"], null];

    /// <summary>Counts the elements of an array.</summary>
    public static int Count(string[] values) => values.Length;

    /// <summary>An indexer that is null.</summary>
    public string this[int index] => null;

    /// <summary>Takes any object.</summary>
    public static string Kind(object value) => $"object {value}";

    /// <summary>Takes an address.</summary>
    public static string Kind(Uri address) => $"address {address}";

    /// <summary>Takes a text.</summary>
    public static string Pair(string text) => text;

    /// <summary>Takes an address, which is no text.</summary>
    public static string Pair(Uri address) => address.Host;

    /// <summary>Finds a text.</summary>
    public static bool TryFind(string key, out string found)
    {
        found = key;
        return key is not null;
    }

    /// <summary>Repeats a text.</summary>
    public virtual string Repeat(string text) => text;

    /// <summary>A nested class in which one member says something about null.</summary>
    public class Inner
    {
        /// <summary>Returns no text.</summary>
        public static string Nothing() => null;

#nullable enable
        /// <summary>May return null.</summary>
        public static string? Maybe() => null;
#nullable disable
    }
}

/// <summary>A class with static members, and some for subclasses, that say nothing about null.</summary>
public class LegacyDefaults
{
    /// <summary>A static property.</summary>
    public static string Current { get; set; }

    /// <summary>A static field.</summary>
    public static string Origin;

    /// <summary>A static property for subclasses.</summary>
    protected static string Secret { get; set; }

    /// <summary>A property for subclasses.</summary>
    protected string Hidden { get; set; }

    /// <summary>An indexer for subclasses.</summary>
    protected string this[int index] => null;

    /// <summary>A property of which a subclass overrides only the setter.</summary>
    public virtual string Shown { get; set; }

    /// <summary>A method with a name like that of a getter.</summary>
    public static string get_Method() => null;
}

/// <summary>Inherits the static members, and overrides only a setter.</summary>
public class LegacySettings : LegacyDefaults
{
    /// <inheritdoc/>
    public override string Shown { set => base.Shown = value; }
}

/// <summary>A generic class that inherits the static members.</summary>
public class LegacyDefaultsOf<T> : LegacyDefaults;

/// <summary>Inherits the static members through a generic class.</summary>
public class LegacyNumbers : LegacyDefaultsOf<int>;

/// <summary>An interface with a static property.</summary>
public interface ILegacyDefaults
{
    /// <summary>A static property.</summary>
    static string Common { get; set; }
}
#nullable restore

/// <summary>An interface whose members may be null.</summary>
public interface IPuzzle
{
    /// <summary>Gets the clue.</summary>
    object? Clue { get; }

    /// <summary>Gets the answer.</summary>
    string? Solve();
}

/// <summary>A class that gives the interface null, and has a method that is never null beside that.</summary>
public class Unsolved : IPuzzle
{
    /// <inheritdoc/>
    public virtual object? Clue => null;

    /// <summary>Gets an answer.</summary>
    public virtual string Solve() => "solved";

    string? IPuzzle.Solve() => null;
}

/// <summary>A class whose answer is never null.</summary>
public class Solved : IPuzzle
{
    /// <inheritdoc/>
    public virtual object? Clue => null;

    /// <inheritdoc/>
    public virtual string Solve() => "solved";
}

/// <summary>An interface with an answer of any type.</summary>
public interface IAnswer
{
    /// <summary>Gets the answer.</summary>
    object? Solve();
}

/// <summary>A generic class that overrides the answer.</summary>
public class SolvedBy<T> : Solved
{
    /// <inheritdoc/>
    public override string Solve() => "solved by one";
}

/// <summary>A class with the answer of a generic one.</summary>
public class SolvedByOne : SolvedBy<int>;

/// <summary>Says that a method which it overrides takes null.</summary>
public class Annotating : Legacy
{
    /// <inheritdoc/>
    public override string Repeat(string? text) => text ?? "nothing";
}

#nullable disable warnings
/// <summary>Says that a method takes no null, although the one that it overrides does.</summary>
public class Rejecting : Annotating
{
    /// <inheritdoc/>
    public override string Repeat(string text) => text;
}
#nullable restore warnings

#nullable disable
/// <summary>Says nothing about null in a method that it overrides.</summary>
public class Unsaying : Annotating
{
    /// <inheritdoc/>
    public override string Repeat(string text) => text;
}
#nullable restore

/// <summary>Has a method with one parameter that may be null, and one that may not.</summary>
public class Labeling
{
    /// <summary>Joins the two.</summary>
    public virtual string Label(string? text, string suffix) => text + suffix;
}

/// <summary>Overrides it and says something about null for only one of the parameters.</summary>
public class HalfLabeling : Labeling
{
    /// <inheritdoc/>
    public override string Label(
        string? text,
#nullable disable
        string suffix
#nullable restore
        ) => $"{text}{suffix ?? "none"}";
}

/// <summary>Has members with arrays that hold no nulls.</summary>
public interface IManifest
{
    /// <summary>Gets an array.</summary>
    string[] Items();

    /// <summary>Gets an array of arrays.</summary>
    string[][] Rows();

    /// <summary>Gets another array.</summary>
    string[] Tags { get; }

    /// <summary>Gets or sets an array.</summary>
    string[] Labels { get; set; }
}

/// <summary>Has the same with arrays that may hold nulls.</summary>
public interface IGappedManifest
{
    /// <inheritdoc cref="IManifest.Items"/>
    string?[] Items();

    /// <inheritdoc cref="IManifest.Rows"/>
    string?[][] Rows();

    /// <inheritdoc cref="IManifest.Tags"/>
    string?[] Tags { get; }

    /// <inheritdoc cref="IManifest.Labels"/>
    string?[] Labels { get; set; }
}

/// <summary>Its arrays hold no nulls.</summary>
public class FullManifest
{
    /// <inheritdoc cref="IManifest.Items"/>
    public virtual string[] Items() => ["full"];

    /// <inheritdoc cref="IManifest.Rows"/>
    public virtual string[][] Rows() => [["full row"]];

    /// <inheritdoc cref="IManifest.Tags"/>
    public virtual string[] Tags => ["full tag"];

    /// <inheritdoc cref="IManifest.Labels"/>
    public virtual string[] Labels { get; set; } = ["full label"];
}

/// <summary>Its arrays may hold nulls.</summary>
public class GappedManifest
{
    /// <inheritdoc cref="IManifest.Items"/>
    public virtual string?[] Items() => [null];

    /// <inheritdoc cref="IManifest.Rows"/>
    public virtual string?[][] Rows() => [[null]];

    /// <inheritdoc cref="IManifest.Tags"/>
    public virtual string?[] Tags => [null];

    /// <inheritdoc cref="IManifest.Labels"/>
    public virtual string?[] Labels { get; set; } = [null];
}

/// <summary>Hides arrays without nulls with some that may hold them.</summary>
public class HidingManifest : FullManifest
{
    /// <inheritdoc cref="IManifest.Items"/>
    public new virtual string?[] Items() => [null];

    /// <inheritdoc cref="IManifest.Rows"/>
    public new virtual string?[][] Rows() => [[null]];

    /// <inheritdoc cref="IManifest.Tags"/>
    public new virtual string?[] Tags => [null];

    /// <inheritdoc cref="IManifest.Labels"/>
    public new virtual string?[] Labels { get; set; } = [null];
}

#nullable disable
/// <summary>Says nothing about null in its arrays.</summary>
public interface IUnmarkedManifest
{
    /// <inheritdoc cref="IManifest.Items"/>
    string[] Items();

    /// <inheritdoc cref="IManifest.Rows"/>
    string[][] Rows();

    /// <inheritdoc cref="IManifest.Tags"/>
    string[] Tags { get; }

    /// <inheritdoc cref="IManifest.Labels"/>
    string[] Labels { get; set; }
}

/// <summary>Says nothing about null in its arrays either.</summary>
public class UnmarkedManifest
{
    /// <inheritdoc cref="IManifest.Items"/>
    public virtual string[] Items() => ["unmarked"];

    /// <inheritdoc cref="IManifest.Rows"/>
    public virtual string[][] Rows() => [["unmarked row"]];

    /// <inheritdoc cref="IManifest.Tags"/>
    public virtual string[] Tags => ["unmarked tag"];

    /// <inheritdoc cref="IManifest.Labels"/>
    public virtual string[] Labels { get; set; } = ["unmarked label"];
}

#nullable restore

/// <summary>Has an array without nulls.</summary>
public interface IItemList
{
    /// <summary>Gets the array.</summary>
    string[] Items();
}

#nullable disable warnings
/// <summary>C# only warns that the array of this class may hold nulls.</summary>
public class ItemList : GappedManifest, IItemList;
#nullable restore warnings

/// <summary>Says that an array holds no nulls, although the one that it overrides may.</summary>
public class FilledItemList : GappedManifest
{
    /// <inheritdoc/>
    public override string[] Items() => ["filled"];
}

/// <summary>Only takes an array without nulls.</summary>
public interface ILabelled
{
    /// <summary>Sets the array.</summary>
    string[] Labels { set; }
}

/// <summary>Only takes an array that may hold nulls.</summary>
public interface IGappedLabelled
{
    /// <inheritdoc cref="ILabelled.Labels"/>
    string?[] Labels { set; }
}

/// <summary>Has an array of numbers.</summary>
public interface INumberList
{
    /// <summary>Gets the array.</summary>
    int[] Items();
}

/// <summary>Has an array of a type parameter that may be null, which a number is not.</summary>
public class ItemsOf<T>
{
    /// <summary>Gets the array.</summary>
    public virtual T?[] Items() => [default];
}

/// <summary>Has an array that may hold nulls.</summary>
public class TextItems : ItemsOf<string>;

/// <summary>Has an array of numbers.</summary>
public class NumberItems : ItemsOf<int>;
