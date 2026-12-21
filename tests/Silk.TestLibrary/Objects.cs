using System.Diagnostics.CodeAnalysis;

namespace System;

/// <summary>A struct that methods change, whose methods differ in what they say about it.</summary>
/// <param name="value">The value to start from.</param>
public struct Counter(int value)
{
    private int _value = value;

    /// <summary>Changes the struct, which C# metadata does not say.</summary>
    public int Next() => ++_value;

    /// <summary>Adds another counter's value to this one's.</summary>
    public int Add(Counter other) => _value += other._value;

    /// <summary>Does not change the struct, and is marked so.</summary>
    public readonly int Peek() => _value;

    /// <summary>Adds the arguments to the value, without changing the struct.</summary>
    public readonly int Sum(int first, int second) => (_value * 100) + (first * 10) + second;

    /// <summary>Changes the struct, although the method it overrides does not.</summary>
    public override string ToString() => $"counter {++_value}";
}

/// <summary>A struct that overrides nothing it inherits.</summary>
public struct Plain;

/// <summary>A struct that declares a constructor without parameters.</summary>
public readonly struct Initialized
{
    private readonly int _value;

    /// <summary>Starts from 42.</summary>
    public Initialized() => _value = 42;

    /// <summary>Gets the value.</summary>
    public int Value() => _value;
}

/// <summary>A type with overloaded constructors, and methods of every kind.</summary>
public class Box
{
    private readonly string _text;

    /// <summary>Holds nothing.</summary>
    public Box() => _text = "nothing";

    /// <summary>Holds a number.</summary>
    public Box(int number) => _text = $"number {number}";

    /// <summary>Holds a text.</summary>
    public Box(string text) => _text = $"text {text}";

    /// <summary>Holds two values.</summary>
    public Box(string first, int second) => _text = $"{first} and {second}";

    /// <summary>Is not usable yet.</summary>
    public Box(Func<string> text) => _text = text();

    /// <summary>Is not virtual, and does not use the object.</summary>
    public int NotVirtual() => 1;

    /// <summary>Is not virtual, and takes an argument.</summary>
    public int NotVirtual(int value) => value;

    /// <summary>Is virtual.</summary>
    public virtual string Describe() => _text;

    /// <summary>Joins the arguments to the text.</summary>
    public string Join(int first, int second) => $"{_text}: {first} {second}";

    /// <summary>Returns no object, without saying so.</summary>
#nullable disable
    public static Box Missing() => null;
#nullable restore

    /// <summary>Is static.</summary>
    public static string Shared() => nameof(Shared);

    /// <summary>A property that has no other use here.</summary>
    public int Size => _text.Length;

    /// <summary>Is not public.</summary>
    protected string Secret() => _text;

    /// <summary>A nested class.</summary>
    /// <param name="text">The text it holds.</param>
    public class Label(string text)
    {
        /// <summary>Returns the text.</summary>
        public string Text() => text;
    }
}

/// <summary>A class that overrides and inherits methods.</summary>
public sealed class SmallBox : Box
{
    /// <inheritdoc/>
    public override string Describe() => "small";
}

/// <summary>An interface, whose methods are called on what implements it.</summary>
public interface IDescribed
{
    /// <summary>Describes the object.</summary>
    string Describe();
}

/// <summary>Makes objects that a program knows only by their interface.</summary>
public static class Described
{
    private sealed class Item : IDescribed
    {
        public string Describe() => nameof(Item);

        public override string ToString() => "an item";
    }

    /// <summary>Makes one.</summary>
    public static IDescribed Make() => new Item();
}

/// <summary>An abstract class.</summary>
public abstract class AbstractBox
{
    /// <summary>Creates it for a derived class.</summary>
    public AbstractBox()
    {
    }
}

/// <summary>A class that only itself can create.</summary>
public sealed class HiddenBox
{
    private HiddenBox()
    {
    }

    /// <summary>Creates one.</summary>
    public static HiddenBox Create() => new();
}

/// <summary>A class with required members.</summary>
public class RequiringBox
{
    /// <summary>Leaves the member to an object initializer.</summary>
    public RequiringBox()
    {
    }

    /// <summary>Sets the required member.</summary>
    [SetsRequiredMembers]
    public RequiringBox(string text) => Text = text;

    /// <summary>Gets the text.</summary>
    public required string Text { get; init; }

    /// <summary>Returns the text.</summary>
    public string Describe() => Text;
}

/// <summary>A struct with a required member and no constructor.</summary>
public struct RequiringPoint
{
    /// <summary>A coordinate.</summary>
    public required int X { get; set; }
}

/// <summary>A struct with a required member, whose only constructor takes it.</summary>
public struct RequiringSize
{
    /// <summary>Sets the required member.</summary>
    [SetsRequiredMembers]
    public RequiringSize(int width) => Width = width;

    /// <summary>A length.</summary>
    public required int Width { get; set; }
}

/// <summary>Members that are obsolete or experimental.</summary>
public class Dated
{
    /// <summary>Creates one.</summary>
    public Dated()
    {
    }

    /// <summary>An obsolete constructor.</summary>
    [Obsolete("Use the other one.")]
    public Dated(int value) => _ = value;

    /// <summary>Is obsolete without a message.</summary>
    [Obsolete]
    public static int Silent() => 1;

    /// <summary>Is obsolete with a message.</summary>
    [Obsolete("Use Silent.", DiagnosticId = "LIB0001")]
    public static int Old() => 2;

    /// <summary>Must not be used.</summary>
    [Obsolete("Gone.", error: true)]
    public static int Removed() => 3;

    /// <summary>May still change.</summary>
    [Experimental("LIB0002")]
    public static int New() => 4;

    /// <summary>One overload that is obsolete.</summary>
    [Obsolete("Use the one for Long.")]
    public static string Pick(int value) => $"int {value}";

    /// <summary>One overload that is not.</summary>
    public static string Pick(long value) => $"long {value}";
}

/// <summary>An obsolete type.</summary>
[Obsolete("Use Dated.")]
public class OldBox
{
    /// <summary>Creates one.</summary>
    public static OldBox Create() => new();

    /// <summary>Returns a number.</summary>
    public int Number() => 5;
}

/// <summary>An experimental type.</summary>
[Experimental("LIB0003")]
public static class Trial
{
    /// <summary>Returns a number.</summary>
    public static int Number() => 6;
}

/// <summary>A class whose private nested class has the name of a public one it inherits.</summary>
public class HidingByType : Box
{
    private static readonly Label Private = new();

    /// <summary>Uses the private class.</summary>
    public static int Value() => Private.Value();

    private new sealed class Label
    {
        public int Value() => 3;
    }
}

/// <summary>A class whose private field has the name of a public nested class it inherits.</summary>
public class HidingByField : Box
{
    private new readonly int Label = 3;

    /// <summary>Returns the private field.</summary>
    public int Value() => Label;
}

/// <summary>A class with the name of a namespace, and a private member with that of a type in it.</summary>
public class Hidden
{
    private readonly int Entry = 3;

    /// <summary>Returns the private field.</summary>
    public int Value() => Entry;
}
