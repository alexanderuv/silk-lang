using System.Diagnostics.CodeAnalysis;

namespace System;

/// <summary>Members that differ in what they say about null.</summary>
public class Person
{
    /// <summary>A field that may be null.</summary>
    public string? Alias;

    /// <summary>A field that is not null.</summary>
    public string Title = "Dr";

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

    /// <summary>Takes any object, or null.</summary>
    public static string Describe(object? value) => value is null ? "null" : $"{value.GetType().Name} {value}";

    /// <summary>Takes a text, or null.</summary>
    public static int LengthOf(string? text) => text?.Length ?? -1;

    /// <inheritdoc/>
    public override string? ToString() => Name;

    /// <summary>Hides the method of <see cref="object"/>, and says that it may return null.</summary>
    public new Type? GetType() => typeof(Person);
}

#nullable disable
/// <summary>Members that say nothing about null.</summary>
public class Legacy
{
    /// <summary>A field that is null.</summary>
    public string Field;

    /// <summary>A property that is null.</summary>
    public Legacy Next { get; set; }

    /// <summary>May return null, and is the only member that says so.</summary>
    [return: MaybeNull]
    public static string Marked() => null;

    /// <summary>Returns no text.</summary>
    public static string Nothing() => null;

    /// <summary>Returns a text.</summary>
    public static string Something() => "something";

    /// <summary>Takes a text, or null.</summary>
    public static bool IsNull(string text) => text is null;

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
#nullable restore
