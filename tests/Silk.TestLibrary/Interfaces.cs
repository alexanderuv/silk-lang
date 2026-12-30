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

/// <summary>An interface whose body for an inherited member calls a member of its own.</summary>
public interface ICountedGreeter : IGreeter
{
    /// <summary>Counts a greeting.</summary>
    void Count();

    string IGreeter.Greeting
    {
        get
        {
            Count();
            return $"Counted, {Target}";
        }
    }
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

/// <summary>An interface that takes the body away that another gives an inherited member, and that of a method.</summary>
public interface IMuteGreeter : ILoudGreeter
{
    abstract string IGreeter.Greeting { get; }

    abstract string IGreeter.Greet(int times);
}

/// <summary>An interface that takes the body of a member away that may be null.</summary>
public interface INamelessGreeter : IGreeter
{
    abstract string? IGreeter.Nick { get; }
}

/// <summary>An interface that gives that member a body again.</summary>
public interface IRenamedGreeter : INamelessGreeter
{
    string? IGreeter.Nick => "renamed";
}

/// <summary>An interface that gives the same member another body.</summary>
public interface INicknamedGreeter : IGreeter
{
    string? IGreeter.Nick => "nicknamed";
}

/// <summary>A class that explicitly implements a member that may be null.</summary>
public class Nicknamed : IGreeter
{
    /// <inheritdoc/>
    public string Target => "nicknamed";

    string? IGreeter.Nick => "own";
}

/// <summary>An abstract class that leaves such a member to the interface.</summary>
public abstract class Nameless : IGreeter
{
    /// <inheritdoc/>
    public string Target => "nameless";
}

/// <summary>A class with a member that does not fit the one that it leaves to the interface.</summary>
public class Parrot : IGreeter
{
    /// <inheritdoc/>
    public string Target => "parrot";

    /// <summary>Is unrelated to <see cref="IGreeter.Greeting"/>.</summary>
    public int Greeting => 7;
}

/// <summary>A class that implements members of its interfaces only explicitly.</summary>
public class Hermit : IGreeter, IDisposable
{
    string IGreeter.Target => "hermit";

    void IDisposable.Dispose() => Console.WriteLine("hermit disposed");
}

/// <summary>An interface with a member like one of <see cref="IGreeter"/>.</summary>
public interface IAddressed
{
    /// <summary>Gets the address.</summary>
    string Target { get; }
}

/// <summary>A class that explicitly implements a member with a body, and one like another that its base class implements.</summary>
public class Recluse : Hermit, IGreeter, IAddressed
{
    string IAddressed.Target => "recluse";

    string IGreeter.Greet(int times) => $"recluse {times}";
}

/// <summary>A class with a public member of another type beside each member that it implements explicitly.</summary>
public class Sociable : IGreeter, IDisposable
{
    /// <summary>Is unrelated to <see cref="IGreeter.Target"/>.</summary>
    public int Target => 7;

    string IGreeter.Target => "sociable";

    /// <summary>Is unrelated to <see cref="IDisposable.Dispose"/>.</summary>
    public int Dispose() => 8;

    void IDisposable.Dispose() => Console.WriteLine("sociable disposed");
}

/// <summary>An interface whose method has a default value.</summary>
public interface IRunner
{
    /// <summary>Runs a number of times.</summary>
    void Run(int times = 3);
}

/// <summary>A class whose public method does not implement the one of the interface like it.</summary>
public class TwoWayRunner : IRunner
{
    /// <summary>Has no default value.</summary>
    public virtual void Run(int times) => Console.WriteLine($"public {times}");

    void IRunner.Run(int times) => Console.WriteLine($"explicit {times}");
}

/// <summary>A class whose explicit implementation only calls the public method.</summary>
public class ForwardingRunner : IRunner
{
    /// <summary>Has no default value.</summary>
    public void Run(int times) => Console.WriteLine($"public {times}");

    void IRunner.Run(int times) => Run(times);
}

/// <summary>A class whose public method hides the one that implements the interface.</summary>
public class HidingRunner : ForwardingRunner
{
    /// <summary>Implements nothing.</summary>
    public new int Run(int times) => times;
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

/// <summary>An interface with overloads of the method that compares any two objects.</summary>
public interface IMatcher
{
    /// <summary>Has no body.</summary>
    bool Equals(int number);

    /// <summary>Compares with a text.</summary>
    bool Equals(string text) => text == "IMatcher";
}

/// <summary>An interface with the names and parameters of methods that every class inherits and none can override.</summary>
public interface IIdentity
{
    /// <summary>Is static in <see cref="object"/>.</summary>
    bool Equals(object first, object second);

    /// <summary>Is static in <see cref="object"/>.</summary>
    bool ReferenceEquals(object first, object second);

    /// <summary>Is protected in <see cref="object"/>.</summary>
    object MemberwiseClone();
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

    /// <summary>Compares an object with a number and with a text.</summary>
    public static string Match(IMatcher matcher) => $"{matcher.Equals(1)} {matcher.Equals("IMatcher")}";

    /// <summary>Uses every member of an <see cref="IGauge"/>.</summary>
    public static string Read(IGauge gauge)
    {
        gauge.Unit += "s";
        return $"{gauge.Level} {gauge.Unit} {gauge.Raise()} {gauge.Raise(1, "one")}";
    }

    /// <summary>Gets what the interface supplies.</summary>
    public static string Supply(IWords words) => words.Supply();

    /// <summary>Greets through the interface.</summary>
    public static string Greet(IGreeter greeter) => $"{greeter.Greeting} {greeter.Greet()}";

    /// <summary>Gets the nickname through the interface.</summary>
    public static string NickOf(IGreeter greeter) => greeter.Nick ?? "none";

    /// <summary>Changes the text through the interface, and reads it again.</summary>
    public static string Rewrite(INote note, string text)
    {
        note.Text = text;
        return note.Text ?? "none";
    }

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

    /// <summary>Has default values that are null, and one that is not, of types that may be null.</summary>
    public virtual string Note(string? text = null, int? count = null, DayOfWeek? day = null, long? size = 5) => $"{text ?? "-"} {count ?? 0} {day ?? DayOfWeek.Friday} {size}";

    /// <summary>Has a default value that metadata has no constant of, and one that is the zero value of a struct.</summary>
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

    /// <summary>Is generic.</summary>
    /// <typeparam name="T">What it supplies.</typeparam>
    public interface ISupplier<T>
    {
        /// <summary>Has a type parameter as its type.</summary>
        T Supply();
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

/// <summary>An interface with a property of the same name that can only be read.</summary>
public interface ILabel
{
    /// <summary>Gets the letter.</summary>
    string Letter { get; }
}

/// <summary>An interface that has the property of each, neither of which can be both read and assigned.</summary>
public interface ILabelledSlot : ILabel, ISlot;

/// <summary>An interface with a body for a method that no program can declare.</summary>
public interface IDefaultIn
{
    /// <summary>Has an <c>in</c> parameter.</summary>
    int Peek(in int value) => value;
}

/// <summary>An interface that gives the method another body.</summary>
public interface IFirstIn : IDefaultIn
{
    int IDefaultIn.Peek(in int value) => value + 1;
}

/// <summary>An interface that gives the method yet another body.</summary>
public interface ISecondIn : IDefaultIn
{
    int IDefaultIn.Peek(in int value) => value + 2;
}

/// <summary>An interface that implements one of several methods with the same name, of an interface in another assembly.</summary>
public interface ITextResources : Resources.IResourceWriter
{
    void Resources.IResourceWriter.AddResource(string name, string? value) { }
}

/// <summary>An interface with one method.</summary>
public interface IWorker
{
    /// <summary>Works.</summary>
    string Work(int hours);
}

/// <summary>A class with a public method beside the one that implements its interface.</summary>
public class Worker : IWorker
{
    string IWorker.Work(int hours) => $"explicit {hours}";

    /// <summary>Does not implement the interface.</summary>
    public string Work(int hours) => $"public {hours}";
}

/// <summary>A class with a public virtual method beside the one that implements its interface.</summary>
public class OpenWorker : IWorker
{
    string IWorker.Work(int hours) => $"explicit {hours}";

    /// <summary>Does not implement the interface.</summary>
    public virtual string Work(int hours) => $"virtual {hours}";
}

/// <summary>A class that lists the interface of its base class again, which changes nothing.</summary>
public class ListedWorker : OpenWorker, IWorker;

/// <summary>A class whose public method implements its interface.</summary>
public class SteadyWorker : IWorker
{
    /// <inheritdoc/>
    public virtual string Work(int hours) => $"steady {hours}";
}

/// <summary>A class that overrides the method.</summary>
public class BusyWorker : SteadyWorker
{
    /// <inheritdoc/>
    public override string Work(int hours) => $"busy {hours}";
}

/// <summary>A class with another method that hides the one for the interface.</summary>
public class HidingWorker : SteadyWorker
{
    /// <summary>Does not implement the interface.</summary>
    public new virtual string Work(int hours) => $"hiding {hours}";
}

/// <summary>
/// A class that lists the interface again, which the hiding method then implements. The compiler emits an explicit one that
/// calls it.
/// </summary>
public class RelistedWorker : HidingWorker, IWorker;

/// <summary>A generic class with an overload before the method that hides the one for the interface.</summary>
/// <typeparam name="T">Not used.</typeparam>
public class OverloadedWorker<T> : SteadyWorker
{
    /// <summary>Works on anything.</summary>
    public virtual string Work(object hours) => $"anything {hours}";

    /// <summary>Does not implement the interface.</summary>
    public new virtual string Work(int hours) => $"overloaded {hours}";
}

/// <summary>A class that lists the interface again.</summary>
public class RelistedOverloadedWorker : OverloadedWorker<int>, IWorker;

/// <summary>A class whose explicit method calls the public one.</summary>
public class FrankWorker : IWorker
{
    string IWorker.Work(int hours)
    {
        return Work(hours);
    }

    /// <summary>Is called for the interface.</summary>
    public virtual string Work(int hours) => $"frank {hours}";
}

/// <summary>A class whose explicit method calls the one that its public method overrides.</summary>
public class LoyalWorker : SteadyWorker, IWorker
{
    string IWorker.Work(int hours) => base.Work(hours);

    /// <summary>Does not implement the interface.</summary>
    public override string Work(int hours) => $"loyal {hours}";
}

/// <summary>An interface with a method of several parameters.</summary>
public interface IAdder
{
    /// <summary>Adds.</summary>
    int Add(int a, int b, int c, int d);
}

/// <summary>A class whose public method implements its interface.</summary>
public class Adder : IAdder
{
    /// <inheritdoc/>
    public virtual int Add(int a, int b, int c, int d) => 0;
}

/// <summary>A class with another method that hides the one for the interface.</summary>
public class HidingAdder : Adder
{
    /// <summary>Does not implement the interface.</summary>
    public new virtual int Add(int a, int b, int c, int d) => a * 1000 + b * 100 + c * 10 + d;
}

/// <summary>A class that lists the interface again.</summary>
public class RelistedAdder : HidingAdder, IAdder;

/// <summary>An interface of whose property another assembly has one that is not virtual.</summary>
public interface IRunning
{
    /// <summary>Gets whether it runs.</summary>
    bool IsRunning { get; }
}

/// <summary>A class that implements the interface with what it inherits from another assembly.</summary>
public class Runner : Diagnostics.Stopwatch, IRunning;

/// <summary>A class with a public virtual property beside the one that implements its interface.</summary>
public class OpenHost : IGreeter
{
    string IGreeter.Target => "explicit";

    /// <summary>Does not implement the interface.</summary>
    public virtual string Target => "virtual";
}

/// <summary>A class with a public method that could not implement its interface.</summary>
public class OddWorker : IWorker
{
    string IWorker.Work(int hours) => $"explicit {hours}";

    /// <summary>Returns something else than the method of the interface.</summary>
    public int Work(int hours) => hours;
}

/// <summary>A class that leaves a member to an interface which gives it another body.</summary>
public class QuietHermit : IQuietGreeter
{
    /// <summary>Gets who is greeted.</summary>
    public string Target => "quiet hermit";
}

/// <summary>An interface with an abstract member that only other interfaces can use.</summary>
public interface IGuarded
{
    /// <summary>Is not accessible to a class.</summary>
    protected void Guard();
}

/// <summary>A class that has the member because an interface implements it.</summary>
public class Sentry : ISelfGuarded;

/// <summary>An interface that implements a member which no class can implement.</summary>
public interface ISelfGuarded : IGuarded
{
    void IGuarded.Guard() { }
}

/// <summary>An interface that takes the body of the member away again.</summary>
public interface IUnguarded : ISelfGuarded
{
    abstract void IGuarded.Guard();
}

/// <summary>A class that implements the member itself, although an interface does it too.</summary>
public class Keeper : ISelfGuarded
{
    void IGuarded.Guard() { }
}

/// <summary>A class with a method like that of <see cref="IGuarded"/>, which it does not have.</summary>
public class Fence
{
    /// <summary>Does not implement the interface.</summary>
    public virtual void Guard() { }
}

/// <summary>An interface that implements the member in another way.</summary>
public interface IGuardedTwice : IGuarded
{
    void IGuarded.Guard() { }
}

/// <summary>An interface with an abstract member that only its assembly can use.</summary>
public interface ISecret
{
    /// <summary>Is not accessible to another assembly.</summary>
    internal string Secret { get; }

    /// <summary>Reads the member.</summary>
    static string Read(ISecret secret) => secret.Secret;
}

/// <summary>An interface that implements the member.</summary>
public interface IOpenSecret : ISecret
{
    string ISecret.Secret => "open";
}

/// <summary>An interface with a setter that only other interfaces can use.</summary>
public interface IGuardedSetter
{
    /// <summary>Can be read by a program.</summary>
    int Value { get; protected set; }
}

/// <summary>An interface with members that nothing can override.</summary>
public interface ILabeled
{
    /// <summary>Gets a name.</summary>
    string Name();

    /// <summary>Is not virtual.</summary>
    sealed string Shout() => $"{Name()}!";

    /// <summary>Is not virtual either.</summary>
    sealed string Label => $"<{Name()}>";
}

/// <summary>A generic class with overloads that only subclasses can use.</summary>
/// <typeparam name="T">The type of the items.</typeparam>
public class Scale<T>
{
    /// <summary>Weighs nothing.</summary>
    protected virtual int Weigh() => 0;

    /// <summary>Weighs an item.</summary>
    protected virtual int Weigh(T item) => 2;
}

/// <summary>A class that is not generic, with the members of one that is.</summary>
public class NumberScale : Scale<int>;

/// <summary>An interface with a property like that of <see cref="Mailbox"/>, which can also be read.</summary>
public interface ILetter
{
    /// <summary>Gets or sets the letter.</summary>
    string Letter { get; set; }
}

/// <summary>An interface that declares a default value.</summary>
public interface IService
{
    /// <summary>Serves.</summary>
    string Serve(int count = 4);
}

/// <summary>A class that repeats the default value of its interface, as C# classes do, with another value.</summary>
public class Service : IService
{
    /// <inheritdoc/>
    public virtual string Serve(int count = 9) => $"service {count}";

    /// <summary>Serves through the interface.</summary>
    public static string Use(IService service) => service.Serve();
}

/// <summary>An interface with members of kinds that no program can declare, which need not be implemented.</summary>
public interface ISignals
{
    /// <summary>Is an event.</summary>
    event Action Rang { add { } remove { } }

    /// <summary>Is static.</summary>
    static virtual int Zero() => 0;

    /// <summary>Can be used.</summary>
    string Describe() => "signals";
}

/// <summary>An interface that gives the members other bodies.</summary>
public interface IFirstSignals : ISignals
{
    event Action ISignals.Rang { add { } remove { } }

    static int ISignals.Zero() => 1;
}

/// <summary>An interface that takes the body of the event away.</summary>
public interface INoSignals : ISignals
{
    abstract event Action ISignals.Rang;
}

/// <summary>An interface that takes the body of the static member away.</summary>
public interface INoZero : ISignals
{
    static abstract int ISignals.Zero();
}

/// <summary>An interface that gives the members yet other bodies.</summary>
public interface ISecondSignals : ISignals
{
    event Action ISignals.Rang { add { } remove { } }

    static int ISignals.Zero() => 2;
}

/// <summary>An interface that extends a generic one and says again that its member has no body.</summary>
public interface INumbers : Collections.Generic.IEnumerable<int>
{
    abstract Collections.Generic.IEnumerator<int> Collections.Generic.IEnumerable<int>.GetEnumerator();

    /// <summary>Gets a name.</summary>
    string Name() => "numbers";
}

/// <summary>A class with the members of a generic interface.</summary>
public class Numbers : INumbers
{
    /// <inheritdoc/>
    public Collections.Generic.IEnumerator<int> GetEnumerator()
    {
        yield return 1;
        yield return 2;
    }

    Collections.IEnumerator Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>An interface that extends a generic one and implements its member.</summary>
public interface IWords : Demanding.ISupplier<string>
{
    string Demanding.ISupplier<string>.Supply() => "word";

    /// <summary>Must be implemented.</summary>
    int Count();
}

/// <summary>A class whose property is abstract.</summary>
public abstract class Lamp
{
    /// <summary>Must be implemented.</summary>
    public abstract int Light { get; set; }

    /// <summary>Makes it brighter.</summary>
    public int Brighten() => Light += 1;
}

/// <summary>A class that implements only one of the accessors.</summary>
public abstract class FixedLamp : Lamp
{
    /// <inheritdoc/>
    public override int Light { get => 5; }
}

/// <summary>An interface that is not to be used.</summary>
[Obsolete("use IGauge")]
public interface IOldGauge
{
    /// <summary>Can be used.</summary>
    string Read() => "old";
}

/// <summary>An interface with a method that must not be used.</summary>
public interface IRemovedSlide
{
    /// <summary>Must not be used.</summary>
    [Obsolete("Gone.", error: true)]
    int Move(int steps);
}

/// <summary>An interface with the same method, which can be used.</summary>
public interface ISlide
{
    /// <summary>Can be used.</summary>
    int Move(int steps);
}

/// <summary>An interface that has the method from both.</summary>
public interface IRemovedAndUsableSlide : IRemovedSlide, ISlide;

/// <summary>An interface with a property and a method that <see cref="ICalendar"/> has too.</summary>
public interface IClock
{
    /// <summary>Has the name of its type.</summary>
    DayOfWeek DayOfWeek { get; }

    /// <summary>Has a default value.</summary>
    string Tell(int hour = 1);
}

/// <summary>An interface that is not related to <see cref="IClock"/>.</summary>
public interface ICalendar
{
    /// <summary>Has another type than the one of the clock.</summary>
    string DayOfWeek { get; }

    /// <summary>Has another default value.</summary>
    string Tell(int hour = 2);
}

/// <summary>A class whose method differs from that of <see cref="ICloneable"/> only in its return type.</summary>
public class LooseCopier
{
    /// <summary>Does not implement the interface as it is.</summary>
    public virtual string Clone() => "loose";
}

/// <summary>A class with a public property beside the one that implements its interface.</summary>
public class HiddenPane : IFramed
{
    Area IFramed.Area { get; set; }

    /// <summary>Does not implement the interface.</summary>
    public Area Area { get; set; }
}

/// <summary>An interface with a member like that of <see cref="IGreeter"/> which no program can declare.</summary>
public interface INicknamed
{
    /// <summary>Has a nullable type.</summary>
    string? Nick => "named";
}

/// <summary>An interface with an array parameter that is not a <c>params</c> one.</summary>
public interface ISummer
{
    /// <summary>Adds numbers.</summary>
    int Sum(int[] numbers) => -1;

    /// <summary>Calls the method.</summary>
    static int Use(ISummer summer) => summer.Sum([1, 2, 3]);
}

/// <summary>A class whose property can be read only by subclasses.</summary>
public class Dropbox
{
    /// <summary>Gets or sets the letter.</summary>
    public virtual string Letter { protected get; set; } = "";
}

/// <summary>A class that implements a member explicitly to which two interfaces give a body.</summary>
public class Grump : IQuietGreeter
{
    /// <inheritdoc/>
    public string Target => "grump";

    string IGreeter.Greeting => "Grr";
}

/// <summary>A class that implements a member with a body.</summary>
public class Optimist : IGreeter
{
    /// <inheritdoc/>
    public string Target => "optimist";

    /// <inheritdoc/>
    public virtual string Greeting => "Yes";
}

/// <summary>A class that leaves a member with a body to the interface.</summary>
public class Shy : IGreeter
{
    /// <inheritdoc/>
    public string Target => "shy";
}

/// <summary>A class with a member like that of the interface, which it does not list, so that it does not implement it.</summary>
public class Bold : Shy
{
    /// <summary>Does not implement the interface.</summary>
    public virtual string Greeting => "Bold";
}

/// <summary>A generic class that overrides a member like that of the interface.</summary>
/// <typeparam name="T">Not used.</typeparam>
public class Brave<T> : Bold
{
    /// <inheritdoc/>
    public override string Greeting => "Brave";
}

/// <summary>Inherits the override of a generic class.</summary>
public class Hero : Brave<int>;

/// <summary>A generic class with a member of its own like that of the interface.</summary>
/// <typeparam name="T">Not used.</typeparam>
public class Quiet<T> : Shy
{
    /// <summary>Does not implement the interface.</summary>
    public virtual string Greeting => "Quiet";
}

/// <summary>A class with a member like that of the interface that may be null.</summary>
public class Mute : Shy
{
    /// <summary>Does not implement the interface.</summary>
    public virtual string? Greeting => null;
}

/// <summary>Inherits the member of a generic class.</summary>
public class Mouse : Quiet<int>;

/// <summary>A generic class that implements a member explicitly.</summary>
/// <typeparam name="T">Not used.</typeparam>
public class Whisper<T> : IGreeter
{
    /// <inheritdoc/>
    public string Target => "whisper";

    string IGreeter.Greeting => "psst";
}

/// <summary>A generic class with a member like the one that its base class implements explicitly.</summary>
/// <typeparam name="T">Not used.</typeparam>
public class Murmur<T> : Whisper<T>
{
    /// <summary>Does not implement the interface.</summary>
    public virtual string Greeting => "Murmur";
}

/// <summary>Inherits both members from generic classes.</summary>
public class Sleeper : Murmur<int>;

/// <summary>An interface of whose property a class can implement one accessor.</summary>
public interface IVolume
{
    /// <summary>Has a body for each accessor.</summary>
    int Volume { get => -1; set { } }
}

/// <summary>A class with a public property beside the one that implements its interface, which has a setter too.</summary>
public class Muffler : IVolume
{
    int IVolume.Volume { get; set; } = 1;

    /// <summary>Does not implement the interface.</summary>
    public virtual int Volume => 5;
}

/// <summary>A class whose explicit property uses the public one.</summary>
public class Loudspeaker : IVolume
{
    int IVolume.Volume { get => Volume; set => Volume = value; }

    /// <summary>Is used for the interface.</summary>
    public virtual int Volume { get; set; } = 3;
}

/// <summary>Implements only the getter.</summary>
public class Display : IVolume
{
    /// <summary>Is hidden.</summary>
    public int Volume => 5;
}

/// <summary>A generic class that hides the property.</summary>
/// <typeparam name="T">Not used.</typeparam>
public class Dimmer<T> : Display
{
    /// <summary>Does not implement the interface.</summary>
    public new virtual int Volume { get => 6; set { } }
}

/// <summary>Overrides only the setter.</summary>
public class Knob : Dimmer<int>
{
    /// <inheritdoc/>
    public override int Volume { set { } }
}

/// <summary>Implements only the setter.</summary>
public class Receiver : IVolume
{
    /// <summary>Is hidden.</summary>
    public int Volume { set { } }
}

/// <summary>A generic class that hides the property.</summary>
/// <typeparam name="T">Not used.</typeparam>
public class Fader<T> : Receiver
{
    /// <summary>Does not implement the interface.</summary>
    public new virtual int Volume { get => 6; set { } }
}

/// <summary>Overrides only the getter.</summary>
public class Slider : Fader<int>
{
    /// <inheritdoc/>
    public override int Volume => 7;
}

/// <summary>An interface that implements a member which <see cref="IWorldGreeter"/> implements too.</summary>
public interface IMarsGreeter : IGreeter
{
    string IGreeter.Target => "mars";
}

/// <summary>A class that leaves an abstract member of its interface to another interface.</summary>
public class Globe : IWorldGreeter;

/// <summary>A class without default values that implements an interface which has one.</summary>
public class PlainService : IService
{
    /// <summary>Has the default value only through the interface.</summary>
    public virtual string Serve(int count) => $"plain {count}";
}

/// <summary>A class with a method like that of <see cref="IService"/>, which it does not have, and a default value.</summary>
public class Server
{
    /// <summary>Has the same default value as the method of the interface.</summary>
    public virtual string Serve(int count = 4) => $"server {count}";
}

/// <summary>A class that implements its interface explicitly.</summary>
public class Original : ICloneable
{
    object ICloneable.Clone() => "copy";
}

/// <summary>An interface with an overloaded member.</summary>
public interface IStamp
{
    /// <summary>Is left out where that of an interface that extends this one fits.</summary>
    string Mark(int value) => $"IStamp {value}";

    /// <summary>Has parameters that no other overload accepts.</summary>
    string Mark(string text) => $"IStamp {text}";
}

/// <summary>An interface that overloads the member of the one that it extends.</summary>
public interface IWideStamp : IStamp
{
    /// <summary>Comes before the one of the extended interface.</summary>
    string Mark(long value) => $"IWideStamp {value}";
}

/// <summary>An interface that extends the same one, with an overload that has no body.</summary>
public interface IBlankStamp : IStamp
{
    /// <summary>Must be implemented.</summary>
    string Mark(double value);
}

/// <summary>An interface whose method an unrelated interface has too.</summary>
public interface IDial
{
    /// <summary>Is one method with that of <see cref="IKnob"/>.</summary>
    string Turn(int value);
}

/// <summary>An interface that overloads the method of the one that it extends.</summary>
public interface IWideDial : IDial
{
    /// <summary>Does not come before that of <see cref="IKnob"/>.</summary>
    string Turn(long value);
}

/// <summary>An interface that is not related to the others.</summary>
public interface IKnob
{
    /// <summary>Is one method with that of <see cref="IDial"/>.</summary>
    string Turn(int value);
}

/// <summary>An interface with members that <see cref="ISecondDeck"/> has too.</summary>
public interface IFirstDeck
{
    /// <summary>Has the same type in the other interface.</summary>
    string Load(string film);

    /// <summary>Has a more specific type in the other interface.</summary>
    object Eject(int slot, int speed);

    /// <summary>Has a type in the other interface that does not fit this one.</summary>
    int Count(int from);

    /// <summary>Has another default value in the other interface.</summary>
    string Wind(int turns, int speed = 1);

    /// <summary>Has no default value in the other interface.</summary>
    string Rewind(int turns, int speed = 3);

    /// <summary>Has a more specific type, but no default value, in the other interface.</summary>
    object Spool(int turns, int speed = 4);

    /// <summary>Has another body in the other interface.</summary>
    string Play(int speed) => $"IFirstDeck {speed}";

    /// <summary>Is there through an interface that overloads it.</summary>
    string Mark(int frame);
}

/// <summary>An interface that is not related to <see cref="IFirstDeck"/>.</summary>
public interface ISecondDeck
{
    /// <summary>Has the same type in the other interface.</summary>
    string Load(string tape);

    /// <summary>Has a more general type in the other interface.</summary>
    string Eject(int tray, int force);

    /// <summary>Has a type in the other interface that does not fit this one.</summary>
    string Count(int start);

    /// <summary>Has another default value in the other interface.</summary>
    string Wind(int rounds, int force = 2);

    /// <summary>Has a default value in the other interface.</summary>
    string Rewind(int rounds, int force);

    /// <summary>Has a more general type, and a default value, in the other interface.</summary>
    string Spool(int rounds, int force);

    /// <summary>Has another body in the other interface.</summary>
    string Play(int rate) => $"ISecondDeck {rate}";

    /// <summary>Has a more specific type in the other interface.</summary>
    object Mark(int position);
}

/// <summary>An interface that overloads a method of the one that it extends.</summary>
public interface IWideDeck : IFirstDeck
{
    /// <summary>Does not come before those of the other interfaces.</summary>
    int Mark(long frame);
}

/// <summary>An interface that extends two with the same methods.</summary>
public interface IBothDecks : IFirstDeck, ISecondDeck;

/// <summary>An interface that lists the same two in the other order.</summary>
public interface IBothDecksReversed : ISecondDeck, IFirstDeck;

/// <summary>An interface that has the methods of the same two and an overload of one of them.</summary>
public interface IWideDecks : IWideDeck, ISecondDeck;

/// <summary>An interface whose methods <see cref="IHidingDeck"/> hides.</summary>
public interface IHiddenDeck
{
    /// <summary>Is hidden by a static method.</summary>
    string Tune(int band) => $"IHiddenDeck {band}";

    /// <summary>Is hidden by a method that no program can use.</summary>
    string Mix(int[] bands) => $"IHiddenDeck {bands.Length}";
}

/// <summary>An interface that hides the methods of the one that it extends.</summary>
public interface IHidingDeck : IHiddenDeck
{
    /// <summary>Hides one that is not static.</summary>
    static new string Tune(int band) => $"IHidingDeck {band}";

    /// <summary>Hides one without <c>params</c>.</summary>
    new string Mix(params int[] bands) => $"IHidingDeck {bands.Length}";
}

/// <summary>An unrelated interface with the same methods.</summary>
public interface IThirdDeck
{
    /// <summary>Has another parameter name in the other interfaces.</summary>
    string Tune(int channel) => $"IThirdDeck {channel}";

    /// <summary>Has another parameter name in the other interfaces.</summary>
    string Mix(int[] channels) => $"IThirdDeck {channels.Length}";
}

/// <summary>Another unrelated interface with the same methods.</summary>
public interface IFourthDeck
{
    /// <summary>Has another parameter name in the other interfaces.</summary>
    string Tune(int frequency) => $"IFourthDeck {frequency}";

    /// <summary>Has another parameter name in the other interfaces.</summary>
    string Mix(int[] frequencies) => $"IFourthDeck {frequencies.Length}";
}

/// <summary>An interface with methods that another one hides, and with the same ones of two unrelated interfaces.</summary>
public interface IHidingDecks : IHidingDeck, IThirdDeck, IFourthDeck;

/// <summary>An interface with static members.</summary>
public interface IStaticDeck
{
    /// <summary>Is static.</summary>
    static int Count => 52;

    /// <summary>Is another method than that of <see cref="IOtherStaticDeck"/>.</summary>
    static string Name(int value) => $"IStaticDeck {value}";
}

/// <summary>An unrelated interface with the same static method.</summary>
public interface IOtherStaticDeck
{
    /// <summary>Is another method than that of <see cref="IStaticDeck"/>.</summary>
    static string Name(int value) => $"IOtherStaticDeck {value}";
}

/// <summary>An interface that extends two with the same static method.</summary>
public interface IStaticDecks : IStaticDeck, IOtherStaticDeck;

/// <summary>An interface that hides static members of another one, and has more kinds of them.</summary>
public interface IStaticCase : IStaticDeck
{
    /// <summary>Is a constant.</summary>
    const int Size = 4;

    /// <summary>Is a field.</summary>
    static int Used;

    /// <summary>Hides the one of <see cref="IStaticDeck"/>.</summary>
    new static int Count => 520;

    /// <summary>Has a setter.</summary>
    static int Open { get; set; } = 1;

    /// <summary>Hides the one of <see cref="IStaticDeck"/>.</summary>
    new static string Name(int value) => $"IStaticCase {value}";

    /// <summary>Is another overload, which is not static.</summary>
    string Name(string value) => $"object {value}";
}

/// <summary>An interface that lists one before the other that hides its members.</summary>
public interface IStaticShelf : IStaticDeck, IStaticCase;

/// <summary>An unrelated interface with a static property that <see cref="IStaticDeck"/> has too.</summary>
public interface IStaticPile
{
    /// <summary>Is another property than that of <see cref="IStaticDeck"/>.</summary>
    static int Count => 3;

    /// <summary>Has the name of its type.</summary>
    static DayOfWeek DayOfWeek => DayOfWeek.Friday;
}

/// <summary>An unrelated interface with the other static property of <see cref="IStaticPile"/>.</summary>
public interface IStaticDay
{
    /// <summary>Is another property than that of <see cref="IStaticPile"/>.</summary>
    static DayOfWeek DayOfWeek => DayOfWeek.Sunday;
}

/// <summary>An unrelated interface with the members of <see cref="IStaticDeck"/>, but not static.</summary>
public interface IObjectPile
{
    /// <summary>Is not static.</summary>
    int Count => 11;

    /// <summary>Is not static.</summary>
    string Name(int value) => $"IObjectPile {value}";
}

/// <summary>An interface that extends one with static members first.</summary>
public interface IStaticAndObjectPile : IStaticDeck, IObjectPile;

/// <summary>An interface that extends one with static members last.</summary>
public interface IObjectAndStaticPile : IObjectPile, IStaticDeck;

/// <summary>An interface that hides a static member with one that only a type parameter gives access to.</summary>
public interface IVirtualDeck : IStaticDeck
{
    /// <summary>Is static and virtual.</summary>
    new static virtual int Count => 9;

    /// <summary>Is static and virtual.</summary>
    new static virtual string Name(int value) => $"IVirtualDeck {value}";
}

/// <summary>An interface with static members that hide ones that are not.</summary>
public interface IStaticOverPile : IObjectPile
{
    /// <summary>Is static.</summary>
    new static int Count => 12;

    /// <summary>Is static.</summary>
    new static string Name(int value) => $"IStaticOverPile {value}";
}

/// <summary>An interface that lists one before the other that hides its members with static ones.</summary>
public interface IPileBeforeStatic : IObjectPile, IStaticOverPile;

/// <summary>An interface that extends two with the same static property.</summary>
public interface IStaticPiles : IStaticDeck, IStaticPile;

/// <summary>An interface that hides static members with ones that are not.</summary>
public interface IObjectDeck : IStaticDeck
{
    /// <summary>Is not static.</summary>
    new int Count { get; }

    /// <summary>Is not static.</summary>
    new string Name(int value);
}

/// <summary>An interface with members that <see cref="ISecondRack"/> has too.</summary>
public interface IFirstRack
{
    /// <summary>Has a setter in the other interface.</summary>
    string this[int slot] { get; }

    /// <summary>Has a type in the other interface that does not fit this one, because this one has a setter.</summary>
    object this[string title] { get; set; }

    /// <summary>Has only a setter in the other interface.</summary>
    string this[char key] { get; }

    /// <summary>Has an <c>out</c> parameter in the other interface.</summary>
    string Measure(ref int length);
}

/// <summary>An interface that is not related to <see cref="IFirstRack"/>.</summary>
public interface ISecondRack
{
    /// <summary>Has no setter in the other interface.</summary>
    string this[int index] { get; set; }

    /// <summary>Has a type in the other interface that does not fit this one.</summary>
    string this[string name] { get; }

    /// <summary>Has only a getter in the other interface.</summary>
    string this[char key] { set; }

    /// <summary>Has a <c>ref</c> parameter in the other interface.</summary>
    string Measure(out int size);
}

/// <summary>An interface that extends two with the same members.</summary>
public interface IBothRacks : IFirstRack, ISecondRack;

/// <summary>An interface whose indexer has both accessors.</summary>
public interface IThirdRack
{
    /// <summary>Has only one of the accessors in each of the other interfaces.</summary>
    string this[char letter] { get; set; }
}

/// <summary>An interface that lists the one with both accessors last.</summary>
public interface IAllRacks : IFirstRack, ISecondRack, IThirdRack;

/// <summary>An interface that lists the one with both accessors last, after the others in the other order.</summary>
public interface IAllRacksReversed : ISecondRack, IFirstRack, IThirdRack;

/// <summary>Makes values known by their interfaces.</summary>
public static class DeckMaker
{
    // Implements the methods of each interface differently, so that a call shows which one it means.
    private sealed class Deck : IBothDecks, IBothDecksReversed, IWideDecks
    {
        string IFirstDeck.Load(string film) => $"IFirstDeck {film}";

        string ISecondDeck.Load(string tape) => $"ISecondDeck {tape}";

        object IFirstDeck.Eject(int slot, int speed) => $"IFirstDeck {slot} {speed}";

        string ISecondDeck.Eject(int tray, int force) => $"ISecondDeck {tray} {force}";

        int IFirstDeck.Count(int from) => from;

        string ISecondDeck.Count(int start) => $"ISecondDeck {start}";

        string IFirstDeck.Wind(int turns, int speed) => $"IFirstDeck {turns} {speed}";

        string ISecondDeck.Wind(int rounds, int force) => $"ISecondDeck {rounds} {force}";

        string IFirstDeck.Rewind(int turns, int speed) => $"IFirstDeck {turns} {speed}";

        string ISecondDeck.Rewind(int rounds, int force) => $"ISecondDeck {rounds} {force}";

        object IFirstDeck.Spool(int turns, int speed) => $"IFirstDeck {turns} {speed}";

        string ISecondDeck.Spool(int rounds, int force) => $"ISecondDeck {rounds} {force}";

        string IFirstDeck.Mark(int frame) => $"IFirstDeck {frame}";

        int IWideDeck.Mark(long frame) => (int)frame;

        object ISecondDeck.Mark(int position) => $"ISecondDeck {position}";
    }

    private sealed class HidingDeck : IHidingDecks;

    private sealed class Rack : IBothRacks, IAllRacks, IAllRacksReversed
    {
        private string _held = "";

        string IFirstRack.this[int slot] => $"IFirstRack {slot}";

        string ISecondRack.this[int index]
        {
            get => $"ISecondRack {index} {_held}";
            set => _held = value;
        }

        object IFirstRack.this[string title]
        {
            get => title;
            set => _held = title;
        }

        string ISecondRack.this[string name] => name;

        string IFirstRack.this[char key] => _held;

        string ISecondRack.this[char key] { set => _held = value; }

        string IThirdRack.this[char letter]
        {
            get => $"IThirdRack {letter} {_held}";
            set => _held = value;
        }

        string IFirstRack.Measure(ref int length) => $"IFirstRack {length++}";

        string ISecondRack.Measure(out int size) => $"ISecondRack {size = 7}";
    }

    /// <summary>Makes one with members that no program can declare.</summary>
    public static IBothRacks MakeRacks() => new Rack();

    /// <summary>Makes one with an indexer that has both accessors in only one of its interfaces.</summary>
    public static IAllRacks MakeAllRacks() => new Rack();

    /// <summary>Makes one whose interfaces are listed in another order.</summary>
    public static IAllRacksReversed MakeAllRacksReversed() => new Rack();

    /// <summary>Makes one whose first interface is <see cref="IFirstDeck"/>.</summary>
    public static IBothDecks MakeBoth() => new Deck();

    /// <summary>Makes one whose first interface is <see cref="ISecondDeck"/>.</summary>
    public static IBothDecksReversed MakeReversed() => new Deck();

    /// <summary>Makes an argument for <see cref="IHiddenDeck.Mix"/>.</summary>
    public static int[] MakeBands() => [1, 2];

    /// <summary>Makes one with methods that another interface hides.</summary>
    public static IHidingDecks MakeHiding() => new HidingDeck();

    /// <summary>Makes one with an overload in an interface that extends one of the two.</summary>
    public static IWideDecks MakeWide() => new Deck();
}

/// <summary>An interface whose setters have bodies.</summary>
public interface IMixer
{
    /// <summary>Gets one, and prints what is set.</summary>
    int Gain { get => 1; set => Console.WriteLine($"gain {value}"); }

    /// <summary>Gets a new point, and prints what is set.</summary>
    Drawing.Point Mark { get => new(1, 2); set => Console.WriteLine($"mark {value.X} {value.Y}"); }
}

/// <summary>An abstract class that leaves the defaults of its interface as they are.</summary>
public abstract class UnmixedBase : IMixer;

/// <summary>An interface with a property that may be null and be set.</summary>
public interface IOptionalLabel
{
    /// <summary>Gets or sets the label.</summary>
    string? Label { get; set; }

    /// <summary>Gets the note.</summary>
    string? Note { get; }
}

/// <summary>An interface with the same properties, which are never null.</summary>
public interface IFixedLabel
{
    /// <summary>Gets the label.</summary>
    string Label { get; }

    /// <summary>Gets the note.</summary>
    string Note { get; }
}

/// <summary>An interface that has the properties of both.</summary>
public interface IAnyLabel : IOptionalLabel, IFixedLabel;

/// <summary>An interface with a label that may be null and cannot be set.</summary>
public interface IReadableLabel
{
    /// <summary>Gets the label.</summary>
    string? Label { get; }
}

/// <summary>An interface that has two labels that may be null.</summary>
public interface IOptionalLabels : IReadableLabel, IOptionalLabel;

/// <summary>An interface with an array property.</summary>
public interface IShelf
{
    /// <summary>Gets the titles.</summary>
    string[] Titles { get; }
}

/// <summary>An interface with a method.</summary>
public interface ITallies
{
    /// <summary>Has the name of the property of <see cref="ITallied"/>.</summary>
    int Count(int by = 1);
}

/// <summary>An interface that is not related to <see cref="ITallies"/>.</summary>
public interface ITallied
{
    /// <summary>Has the name of the method of <see cref="ITallies"/>.</summary>
    string Count { get; }
}

/// <summary>An interface with a method and a property of one name.</summary>
public interface ITalliesBoth : ITallies, ITallied;

/// <summary>An interface that has only the method.</summary>
public interface ITalliesAnew : ITallied
{
    /// <summary>Hides the property.</summary>
    new int Count(int by = 2);
}

/// <summary>A class that has the interfaces, and no public member.</summary>
public sealed class Tallier : ITalliesBoth, ITalliesAnew
{
    string ITallied.Count => "property";

    int ITallies.Count(int by) => by;

    int ITalliesAnew.Count(int by) => by * 10;
}

/// <summary>A class that leaves the defaults of its interface as they are.</summary>
public class Unmixed : IMixer;

/// <summary>A struct that leaves the defaults of its interface as they are.</summary>
public struct UnmixedValue : IMixer;

/// <summary>An unrelated interface with the property of <see cref="IObjectPile"/>.</summary>
public interface ICountedPile
{
    /// <summary>Has no body.</summary>
    int Count { get; }
}

/// <summary>An interface with a property of a generic type.</summary>
public interface IArchive
{
    /// <summary>Has two other bodies.</summary>
    Collections.Generic.List<int> Books => [];
}

/// <summary>An interface with another body for the property.</summary>
public interface ILeftArchive : IArchive
{
    Collections.Generic.List<int> IArchive.Books => [1];
}

/// <summary>An interface with a third body for the property.</summary>
public interface IRightArchive : IArchive
{
    Collections.Generic.List<int> IArchive.Books => [2];
}

/// <summary>An interface with a method that is not static.</summary>
public interface IShortReel
{
    /// <summary>Has other parameters in the other interfaces.</summary>
    string Spin(int turns) => $"IShortReel {turns}";
}

/// <summary>An interface with a static overload of a method that is not static.</summary>
public interface IStaticShortReel : IShortReel
{
    /// <summary>Has other parameters in the other interfaces.</summary>
    static string Spin(double turns) => $"IStaticShortReel {turns}";
}

/// <summary>An unrelated interface with a method that is not static.</summary>
public interface ILongReel
{
    /// <summary>Has other parameters in the other interfaces.</summary>
    string Spin(long turns) => $"ILongReel {turns}";
}

/// <summary>An unrelated interface with a static overload of a method that is not static.</summary>
public interface IStaticLongReel : ILongReel
{
    /// <summary>Has other parameters in the other interfaces.</summary>
    static string Spin(object turns) => $"IStaticLongReel {turns}";
}
