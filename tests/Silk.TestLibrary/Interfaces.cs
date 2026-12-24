namespace System;

/// <summary>An interface whose members can be implemented in several ways.</summary>
public interface IGauge
{
    /// <summary>Gets the level.</summary>
    int Level { get; }

    /// <summary>Gets or sets the unit.</summary>
    string Unit { get; set; }

    /// <summary>Raises the level.</summary>
    int Raise(int by = 5, string note = "up");
}

/// <summary>An interface with default members.</summary>
public interface IGreeter
{
    /// <summary>Gets who is greeted.</summary>
    string Target { get; }

    /// <summary>Gets a greeting.</summary>
    string Greeting => $"Hello, {Target}";

    /// <summary>Greets a number of times.</summary>
    string Greet(int times = 2) => string.Concat(Linq.Enumerable.Repeat($"{Greeting}!", times));

    /// <summary>Has a type parameter, but need not be implemented.</summary>
    T Echo<T>(T value) => value;

    /// <summary>May be given null, but need not be implemented.</summary>
    string Quote(string? text) => $"<{text}>";

    /// <summary>May be null, but need not be implemented.</summary>
    string? Nick => null;
}

/// <summary>An interface that gives an inherited member another body.</summary>
public interface ILoudGreeter : IGreeter
{
    string IGreeter.Greeting => $"HELLO, {Target}";
}

/// <summary>An interface that gives the same member yet another body.</summary>
public interface IQuietGreeter : IGreeter
{
    string IGreeter.Greeting => $"hello, {Target}";
}

/// <summary>An interface that implements an inherited abstract member.</summary>
public interface IWorldGreeter : IGreeter
{
    string IGreeter.Target => "world";
}

/// <summary>An interface that takes the body of an inherited member away.</summary>
public interface ISilentGreeter : IGreeter
{
    abstract string IGreeter.Greeting { get; }
}

/// <summary>A class that implements members of its interfaces only explicitly.</summary>
public class Hermit : IGreeter, IDisposable
{
    string IGreeter.Target => "hermit";

    void IDisposable.Dispose() => Console.WriteLine("hermit disposed");
}

/// <summary>A class with members like those of <see cref="IGauge"/>, which it does not implement.</summary>
public class ManualGauge
{
    /// <summary>Gets the level.</summary>
    public int Level => 3;

    /// <summary>Gets or sets the unit.</summary>
    public virtual string Unit { get; set; } = "bar";

    /// <summary>Raises the level.</summary>
    public int Raise(int by, string note) => Level + by;
}

/// <summary>Two interfaces, of which the second hides a member of the first.</summary>
public interface IOrigin
{
    /// <summary>Gets the value.</summary>
    object Value { get; }
}

/// <summary>An interface that returns a more specific type.</summary>
public interface ITextOrigin : IOrigin
{
    /// <summary>Gets the value as text.</summary>
    new string Value { get; }
}

/// <summary>An interface whose member differs from the hidden one by boxing.</summary>
public interface INumberOrigin : IOrigin
{
    /// <summary>Gets the value as a number.</summary>
    new int Value { get; }
}

/// <summary>Members that use objects only through their interfaces and base classes.</summary>
public static class Clients
{
    /// <summary>Disposes of an object, as a C# <c>using</c> does.</summary>
    public static void Use(IDisposable resource)
    {
        using (resource)
            Console.WriteLine("using");
    }

    /// <summary>Copies an object.</summary>
    public static object Copy(ICloneable value) => value.Clone();

    /// <summary>Uses every member of an <see cref="IGauge"/>.</summary>
    public static string Read(IGauge gauge)
    {
        gauge.Unit += "s";
        return $"{gauge.Level} {gauge.Unit} {gauge.Raise()} {gauge.Raise(1, "one")}";
    }

    /// <summary>Greets through the interface.</summary>
    public static string Greet(IGreeter greeter) => $"{greeter.Greeting} {greeter.Greet()}";

    /// <summary>Reads both values.</summary>
    public static string Values(ITextOrigin source) => $"{source.Value} {((IOrigin)source).Value}";
}

/// <summary>A class whose members a program can override, and that calls them itself.</summary>
public abstract class Recorder
{
    /// <summary>Must be implemented.</summary>
    public abstract string Title { get; }

    /// <summary>Can be assigned only by subclasses.</summary>
    public virtual int Volume { get; protected set; } = 1;

    /// <summary>Gets a more general type than an override can.</summary>
    public virtual object Source => "tape";

    /// <summary>Has default values of several types.</summary>
    public virtual string Record(int seconds = 30, string label = "take", DayOfWeek day = DayOfWeek.Friday, char side = 'A', double speed = 1.5)
        => $"{seconds} {label} {day} {side} {speed.ToString(Globalization.CultureInfo.InvariantCulture)}";

    /// <summary>Has default values that metadata has no constant of.</summary>
    public virtual string Pay(decimal price = 2.5m, DateTime day = default) => $"{price.ToString(Globalization.CultureInfo.InvariantCulture)} {day.Year}";

    /// <summary>Must be implemented too.</summary>
    protected abstract int Count(string what);

    /// <summary>Can be overridden by subclasses in other assemblies as a <c>protected</c> member.</summary>
    protected internal virtual string Mark() => "recorder";

    /// <summary>Copies the recorder.</summary>
    public virtual Recorder Copy() => this;

    /// <summary>Uses every member.</summary>
    public string Report()
    {
        Volume += 10;
        return $"{Title} {Volume} {Source} {Record()} {Pay()} {Count("x")} {Mark()} {Copy().Title}";
    }
}

/// <summary>A class with virtual members that no program can override yet.</summary>
public class Intricate
{
    /// <summary>Is an event.</summary>
    public virtual event Action? Changed;

    /// <summary>Can be assigned only while the object is created.</summary>
    public virtual int Start { get; init; }

    /// <summary>May be null.</summary>
    public virtual string? Nick => null;

    /// <summary>Has a type parameter.</summary>
    public virtual T Echo<T>(T value) => value;

    /// <summary>Has an <c>out</c> parameter.</summary>
    public virtual bool Find(string key, out int value) => (value = key.Length) > 0;

    /// <summary>Has a <c>ref</c> parameter.</summary>
    public virtual void Grow(ref int value) => value++;

    /// <summary>Has an <c>in</c> parameter.</summary>
    public virtual int Peek(in int value) => value;

    /// <summary>Has a <c>params</c> parameter.</summary>
    public virtual int Sum(params int[] values) => values.Length;

    /// <summary>May be given null.</summary>
    public virtual string Quote(string? text) => $"<{text}>";

    /// <summary>May be given no number.</summary>
    public virtual string Number(int? value) => $"{value}";

    /// <summary>Has a generic type.</summary>
    public virtual int Length(Collections.Generic.List<int> values) => values.Count;

    /// <summary>Has a <c>ref struct</c> type.</summary>
    public virtual int Width(ReadOnlySpan<char> text) => text.Length;

    /// <summary>Has a delegate type.</summary>
    public virtual void Run(Threading.ThreadStart action) => action();

    /// <summary>Raises the event.</summary>
    public void Raise() => Changed?.Invoke();
}

/// <summary>Interfaces that require a member which no program can declare yet.</summary>
public static class Demanding
{
    /// <summary>Requires an event.</summary>
    public interface IEvent
    {
        /// <summary>Is an event.</summary>
        event Action Changed;
    }

    /// <summary>Requires an indexer.</summary>
    public interface IIndexer
    {
        /// <summary>Is an indexer.</summary>
        int this[int index] { get; }
    }

    /// <summary>Requires a static member.</summary>
    public interface IStatic
    {
        /// <summary>Is static.</summary>
        static abstract int Zero();
    }

    /// <summary>Requires a generic method.</summary>
    public interface IGenericMethod
    {
        /// <summary>Has a type parameter.</summary>
        T Echo<T>(T value);
    }

    /// <summary>Requires a property that is assigned only while the object is created.</summary>
    public interface IInit
    {
        /// <summary>Is assigned only then.</summary>
        int Start { get; init; }
    }

    /// <summary>Requires a method with an <c>out</c> parameter.</summary>
    public interface IOut
    {
        /// <summary>Has an <c>out</c> parameter.</summary>
        bool Find(string key, out int value);
    }

    /// <summary>Requires a method with a <c>ref</c> parameter.</summary>
    public interface IRef
    {
        /// <summary>Has a <c>ref</c> parameter.</summary>
        void Grow(ref int value);
    }

    /// <summary>Requires a method with an <c>in</c> parameter.</summary>
    public interface IIn
    {
        /// <summary>Has an <c>in</c> parameter.</summary>
        int Peek(in int value);
    }

    /// <summary>Requires a method with a <c>params</c> parameter.</summary>
    public interface IParams
    {
        /// <summary>Has a <c>params</c> parameter.</summary>
        int Sum(params int[] values);
    }

    /// <summary>Requires a method that may be given null.</summary>
    public interface INullable
    {
        /// <summary>May be given null.</summary>
        string Quote(string? text);
    }

    /// <summary>Requires a property that may have no number.</summary>
    public interface INullableValue
    {
        /// <summary>May have none.</summary>
        int? Number { get; }
    }

    /// <summary>Requires a method with a generic type.</summary>
    public interface IGenericType
    {
        /// <summary>Has a generic type.</summary>
        Collections.Generic.List<int> Values();
    }

    /// <summary>Requires a method with a <c>ref struct</c> type.</summary>
    public interface IRefStruct
    {
        /// <summary>Has a <c>ref struct</c> type.</summary>
        int Width(ReadOnlySpan<char> text);
    }

    /// <summary>Requires a member through an interface that it extends.</summary>
    public interface IInherited : IDisposable, IEvent;

    /// <summary>Requires a member that no other assembly can see.</summary>
    public interface IHidden
    {
        /// <summary>Is not accessible.</summary>
        internal void Hide();
    }

    /// <summary>Requires an event of its subclasses.</summary>
    public abstract class Base
    {
        /// <summary>Is an event.</summary>
        public abstract event Action Changed;
    }

    /// <summary>Has the event of <see cref="IEvent"/>, which it does not implement.</summary>
    public class Eventful
    {
        /// <summary>Is an event.</summary>
        public virtual event Action? Changed;

        /// <summary>Raises the event.</summary>
        public void Raise() => Changed?.Invoke();
    }
}

/// <summary>A class with a property that cannot be read.</summary>
public class Mailbox
{
    /// <summary>Can only be assigned.</summary>
    public virtual string Letter { set => Console.WriteLine($"Mailbox got {value}"); }

    /// <summary>Assigns the property.</summary>
    public void Deliver(string letter) => Letter = letter;
}

/// <summary>An interface with a property that cannot be read.</summary>
public interface ISlot
{
    /// <summary>Can only be assigned.</summary>
    string Letter { set; }

    /// <summary>Assigns the property.</summary>
    void Drop(string letter) => Letter = letter;
}
