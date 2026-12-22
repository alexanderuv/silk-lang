using System.Diagnostics.CodeAnalysis;

// Collecting coverage rewrites an assembly, and with it the default values that programs under test read.
[assembly: ExcludeFromCodeCoverage]

namespace System;

/// <summary>
/// Static members that Silk programs under test call, or cannot use, each for one reason.
/// </summary>
public static class Library
{
    /// <summary>An event.</summary>
    public static event Action? Changed;

    /// <summary>The number of times <see cref="Count"/> was called.</summary>
    public static int Calls { get; private set; }

    /// <summary>Counts a call and returns the count, a result a program may ignore.</summary>
    public static int Count() => ++Calls;

    /// <summary>Raises <see cref="Changed"/>.</summary>
    public static void Raise() => Changed?.Invoke();

    /// <summary>Takes a generic type.</summary>
    public static int TakesGenericType(List<int> values) => values.Count;

    /// <summary>Is generic.</summary>
    public static T IsGeneric<T>(T value) => value;

    /// <summary>Takes a delegate.</summary>
    public static void TakesDelegate(Action action) => action();

    /// <summary>Takes any number of arguments.</summary>
    public static int TakesParams(params int[] values) => values.Length;

    /// <summary>Takes any number of arguments, in a span.</summary>
    public static int TakesParamsSpan(params ReadOnlySpan<int> values) => values.Length;

    /// <summary>Returns a <c>ref</c>.</summary>
    public static ref int ReturnsRef() => ref s_value;

    private static int s_value;

    /// <summary>Takes a <c>ref struct</c>.</summary>
    public static int TakesRefStruct(Window window) => window.Size;

    /// <summary>Takes a nullable value.</summary>
    public static int TakesNullable(int? value) => value ?? 0;

    /// <summary>Has a default value.</summary>
    public static int HasDefault(int value, int other = 1) => value + other;

    /// <summary>Takes a native-sized integer.</summary>
    public static long TakesNativeInteger(nint value) => value;

    /// <summary>Takes an array with two dimensions.</summary>
    public static int TakesMatrix(int[,] values) => values.Length;

    /// <summary>Takes a pointer.</summary>
    public static unsafe int TakesPointer(int* value) => *value;

    /// <summary>Takes a function pointer.</summary>
    public static unsafe void TakesFunctionPointer(delegate*<void> function) => function();

    /// <summary>Takes any number of arguments of any type.</summary>
    public static void TakesArgList(__arglist)
    {
    }

    /// <summary>A nested type.</summary>
    /// <param name="Text">A text.</param>
    public readonly record struct Nested(string Text);

    /// <summary>Returns a value of a nested type.</summary>
    public static Nested Inner() => new("inner");

    /// <summary>Takes a value of a nested type.</summary>
    public static string Describe(Nested nested) => nested.Text;

    /// <summary>One overload that Silk can use, and others that it cannot.</summary>
    public static string Mixed(string value) => $"string {value}";

    /// <inheritdoc cref="Mixed(string)"/>
    public static string Mixed(ReadOnlySpan<char> value) => $"span {value}";

    /// <inheritdoc cref="Mixed(string)"/>
    public static string Mixed(Func<string> value) => $"function {value()}";

    /// <inheritdoc cref="Mixed(string)"/>
    public static string Mixed<T>(List<T> value) => $"list {value.Count}";

    /// <inheritdoc cref="Mixed(string)"/>
    public static string Mixed(params string[] values) => $"params {values.Length}";

    /// <inheritdoc cref="Mixed(string)"/>
    public static unsafe string Mixed(char* value, int length) => $"pointer {new string(value, 0, length)}";
}

/// <summary>A <c>ref struct</c>.</summary>
/// <param name="size">Its size.</param>
public readonly ref struct Window(int size)
{
    /// <summary>Gets the size.</summary>
    public int Size { get; } = size;
}

/// <summary>A <c>ref struct</c> that its author marked as obsolete.</summary>
[Obsolete("Use Window.", error: true)]
public ref struct OldWindow;

/// <summary>A generic type.</summary>
/// <typeparam name="T">The type of the value it could hold.</typeparam>
public static class Holder<T>
{
    /// <summary>Returns the default value as text.</summary>
    public static string Describe() => $"{default(T)}";
}

/// <summary>An interface with a static method that each implementation gives a body.</summary>
public interface IMaker
{
    /// <summary>Makes a value.</summary>
    static abstract int Make();
}

/// <summary>A base class, whose static methods its derived class inherits.</summary>
public class Shape
{
    /// <summary>Returns the name of the declaring type.</summary>
    public static string Kind() => nameof(Shape);

    /// <summary>Is hidden by the derived class.</summary>
    public static string Pick(string value) => $"{nameof(Shape)} {value}";

    /// <summary>Has more parameters than the one in the derived class, so it is not hidden.</summary>
    public static string Pick(string value, int count) => $"{nameof(Shape)} {value} {count}";

    /// <summary>Is not static.</summary>
    public string Name() => nameof(Shape);

    /// <summary>Is not public.</summary>
    protected static string Secret() => nameof(Shape);

    /// <summary>Has a setter that is more visible than its getter.</summary>
    protected static int Sides { private get; set; }

    /// <summary>A nested type that is not public.</summary>
    protected static class Hidden
    {
    }

    /// <summary>A generic type declared before others of its name.</summary>
    /// <typeparam name="T">An unused type parameter.</typeparam>
    protected static class Twice<T>
    {
    }

    /// <summary>A type that a program will be able to use.</summary>
    public static class Twice
    {
    }

    /// <summary>A generic type that is not public, declared before a public one of its name.</summary>
    /// <typeparam name="T">An unused type parameter.</typeparam>
    protected static class Several<T>
    {
    }

    /// <summary>A public generic type.</summary>
    /// <typeparam name="T1">An unused type parameter.</typeparam>
    /// <typeparam name="T2">Another unused type parameter.</typeparam>
    public static class Several<T1, T2>
    {
    }

    /// <summary>An overload that no other type can use.</summary>
    private static int Overloaded() => Overloaded(1);

    /// <summary>An overload that a derived type can use.</summary>
    protected static int Overloaded(int value) => value == 0 ? Overloaded() : value;

    /// <summary>A nested generic type.</summary>
    /// <typeparam name="T">An unused type parameter.</typeparam>
    public static class Part<T>
    {
    }

    /// <summary>A nested generic type that is not public.</summary>
    /// <typeparam name="T">An unused type parameter.</typeparam>
    protected static class HiddenPart<T>
    {
    }
}

/// <summary>A class that inherits static methods.</summary>
public sealed class Circle : Shape
{
    /// <summary>Hides <see cref="Shape.Pick(string)"/>.</summary>
    public static new string Pick(string value) => $"{nameof(Circle)} {value}";
}

/// <summary>A generic class, whose static methods its derived class inherits.</summary>
/// <typeparam name="T">The type of the value it could hold.</typeparam>
public class GenericBase<T>
{
    /// <summary>Returns the name of the type argument.</summary>
    public static string Argument() => typeof(T).Name;
}

/// <summary>A class that derives from a constructed type.</summary>
public sealed class GenericDerived : GenericBase<int>;

/// <summary>An interface with a static method that has a body.</summary>
public interface IRoot
{
    /// <summary>Returns the name of the interface.</summary>
    static string Root() => nameof(IRoot);
}

/// <summary>An interface between two others.</summary>
public interface IBranch : IRoot;

/// <summary>An interface that has the members of those it extends.</summary>
public interface ILeaf : IBranch;

/// <summary>A class that does not inherit the static methods of its interfaces.</summary>
public sealed class Leaf : ILeaf;

/// <summary>A struct that does not inherit the static methods of its interfaces.</summary>
public readonly struct LeafValue : ILeaf;
