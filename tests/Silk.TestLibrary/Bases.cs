namespace System;

/// <summary>A class that others can extend, with members of every kind.</summary>
public class Vehicle
{
    /// <summary>The number of wheels.</summary>
    public int Wheels = 4;

    /// <summary>The number of vehicles created.</summary>
    public static int Created;

    /// <summary>The largest number of wheels.</summary>
    public const int MaxWheels = 18;

    /// <summary>Creates one with a name that may be left out.</summary>
    public Vehicle(string name = "vehicle", int speed = 10)
    {
        Name = name;
        Speed = speed;
        Created++;
        Report("Vehicle");
    }

    /// <summary>Can be called only by subclasses.</summary>
    protected Vehicle(int speed, bool isFast)
        : this(isFast ? "fast" : "slow", speed)
    {
    }

    /// <summary>Gets the name.</summary>
    public string Name { get; }

    /// <summary>Gets or sets the speed.</summary>
    public int Speed { get; set; }

    /// <summary>Can be used only by subclasses.</summary>
    protected int Hidden { get; set; } = 7;

    /// <summary>Cannot be read.</summary>
    public int Target { set => Speed = value; }

    /// <summary>Describes the vehicle.</summary>
    public string Describe() => $"{Name} at {Speed} on {Wheels}";

    /// <summary>Describes a number.</summary>
    public string Describe(int number) => $"number {number}";

    /// <summary>Is static.</summary>
    public static string Kind() => "kind";

    /// <summary>Can be used only by subclasses.</summary>
    protected string Secret() => "secret";

    /// <summary>Writes which constructor runs.</summary>
    protected virtual void Report(string type) => Console.WriteLine($"{type}: {Name}");

    /// <summary>A type nested in the class.</summary>
    public class Wheel
    {
        /// <summary>Its size.</summary>
        public int Size = 16;
    }

    /// <summary>A nested type that only subclasses can use.</summary>
    protected class Engine;
}

/// <summary>A class that extends another one of .NET.</summary>
public class Truck(string name) : Vehicle(name, 5)
{
    /// <summary>Gets the load.</summary>
    public int Load { get; set; } = 100;

    /// <summary>Describes a text.</summary>
    public string Describe(string text) => $"text {text}";

    /// <summary>Takes a number that has no default.</summary>
    public string Haul(int load) => $"haul {load}";

    /// <summary>Takes a number that may be left out.</summary>
    public string Tow(int load = 2) => $"tow {load}";
}

/// <summary>An abstract class without abstract members.</summary>
public abstract class Complete
{
    /// <summary>Greets.</summary>
    public string Greet() => $"hello from {GetType().Name}";
}

/// <summary>An abstract class with an abstract member that subclasses can implement.</summary>
public abstract class Form
{
    /// <summary>Must be implemented.</summary>
    public abstract double Area();

    /// <summary>Must be implemented too.</summary>
    protected abstract int Corners { get; }
}

/// <summary>An abstract class that leaves an abstract member for its subclasses.</summary>
public abstract class PartialForm : Form
{
    /// <inheritdoc/>
    public override double Area() => 1;
}

/// <summary>An abstract class that implements every abstract member of its base classes.</summary>
public abstract class FullForm : PartialForm
{
    /// <inheritdoc/>
    protected override int Corners => 4;
}

/// <summary>An abstract class that only its own assembly can extend.</summary>
public abstract class Closed
{
    /// <summary>Cannot be implemented by another assembly.</summary>
    internal abstract void Implement();
}

/// <summary>An abstract class with an abstract member that only subclasses in its own assembly can implement.</summary>
public abstract class HalfClosed
{
    /// <summary>Cannot be implemented by another assembly.</summary>
    private protected abstract int Value { get; }
}

/// <summary>A class whose constructors no other assembly can call.</summary>
public class Unconstructible
{
    private Unconstructible(int number) => _ = number;

    internal Unconstructible()
    {
    }

    /// <summary>Creates one.</summary>
    public static Unconstructible Create() => new(1);
}

/// <summary>A class whose members its subclass hides from everyone but its own subclasses.</summary>
public class Ladder
{
    /// <summary>Is hidden by a <c>protected</c> property.</summary>
    public int Level => 1;

    /// <summary>Is hidden by a <c>protected</c> method.</summary>
    public int Step() => 1;

    /// <summary>Is a worse match than a <c>protected</c> overload.</summary>
    public int Pick(object value) => 1;

    /// <summary>Is hidden by a <c>protected</c> static method.</summary>
    public static int Shared() => 1;
}

/// <summary>A class that hides <c>public</c> members with <c>protected</c> ones.</summary>
public class Guarded : Ladder
{
    /// <summary>Hides the public property.</summary>
    protected new int Level => 2;

    /// <summary>Hides the public method.</summary>
    protected new int Step() => 2;

    /// <summary>Is an overload only for subclasses.</summary>
    protected int Pick(string value) => 2;

    /// <summary>Hides the public static method.</summary>
    protected static new int Shared() => 2;
}

/// <summary>A class with members that a program is warned about, that may be null, or that it cannot use yet.</summary>
public class Awkward
{
    /// <summary>May be null.</summary>
    public string? Maybe;

    /// <summary>May be null too.</summary>
    public string? MaybeToo => null;

    /// <summary>Is not usable yet.</summary>
#pragma warning disable CS0067
    public event Action? Changed;
#pragma warning restore CS0067

    /// <summary>Is obsolete to call.</summary>
    [Obsolete("Pass a number.")]
    public Awkward()
    {
    }

    /// <summary>Takes a number.</summary>
    public Awkward(int number) => Maybe = $"{number}";

    /// <summary>Is not usable yet.</summary>
    public class Generic<T>;

    /// <summary>Can be extended, but is obsolete.</summary>
    [Obsolete("Use another one.")]
    public class Old
    {
        /// <summary>Is not obsolete itself.</summary>
        public class Inner;
    }
}

/// <summary>A struct with a field.</summary>
public struct Corner
{
    /// <summary>Its position.</summary>
    public int X;
}

/// <summary>A class with members and accessors that only subclasses can use.</summary>
public class Partly
{
    /// <summary>Can be assigned only by subclasses.</summary>
    public int Written { get; protected set; } = 1;

    /// <summary>Can be read only by subclasses.</summary>
    public int Read { protected get; set; } = 1;

    /// <summary>Holds a struct that only subclasses can store.</summary>
    public Corner Place { get; protected set; }

    /// <summary>Has the name of a top-level function of a test.</summary>
    protected int Taken { get; set; }

    /// <summary>Takes any value.</summary>
    public int this[object key] => 1;

    /// <summary>Fits a number better.</summary>
    protected int this[int index] => 2;

    /// <summary>A generic type for subclasses.</summary>
    protected class Many<T>;
}

/// <summary>A class that hides the <c>public</c> indexer with a <c>protected</c> one, which can only be assigned.</summary>
public class PartlyHiding : Partly
{
    /// <summary>Hides the indexer.</summary>
    protected new int this[object key]
    {
        set => Written = value;
    }
}

/// <summary>A class with static members of its own type, some of which only subclasses can use.</summary>
public class Depot(DayOfWeek day)
{
    /// <summary>Takes a number instead.</summary>
    public Depot(int number)
        : this((DayOfWeek)number)
    {
    }

    /// <summary>Gets the day it opens.</summary>
    public DayOfWeek Day { get; } = day;

    /// <summary>Gets one that everyone can use.</summary>
    public static Depot Central { get; } = new(DayOfWeek.Tuesday);

    /// <summary>Gets one that only subclasses can use.</summary>
    protected static Depot Spare { get; } = new(DayOfWeek.Sunday);

    /// <summary>Creates one for a number.</summary>
    public static Depot Make(int number) => new(number);

    /// <summary>Creates one, only for subclasses.</summary>
    protected static Depot Make() => new(DayOfWeek.Sunday);

    /// <summary>Creates one, only for subclasses, and has no other overload.</summary>
    protected static Depot Build() => new(DayOfWeek.Sunday);

    /// <summary>A nested type that only subclasses can use.</summary>
    protected class Bay;
}

/// <summary>A class whose methods cannot be overridden, though the runtime has them as virtual.</summary>
public class Monument : IComparable
{
    /// <summary>Is <c>sealed</c>.</summary>
    public sealed override string ToString() => "Monument";

    /// <summary>Is virtual only because it implements an interface member.</summary>
    public int CompareTo(object? obj) => 0;
}

/// <summary>A class with a method that hides one of <c>object</c>.</summary>
public class Signpost
{
    /// <summary>Is not that of <c>object</c>.</summary>
    public new virtual string ToString() => "Signpost";
}

/// <summary>A class with methods that take a number or null, which are not those that take a number.</summary>
public class Dial
{
    /// <summary>Can be overridden.</summary>
    public virtual string Turn(int? steps) => $"Dial.Turn {steps ?? 0}";

    /// <summary>Cannot be overridden.</summary>
    public string Read(int? unit) => $"Dial.Read {unit ?? 0}";

    /// <summary>Has type parameters that its parameter does not use.</summary>
    public virtual void Set<TUnit, TScale>(int steps) { }

    /// <summary>Takes any number of them.</summary>
    public virtual int Sum(params int?[] steps) => steps.Sum() ?? 0;
}

/// <summary>A class with members that only its own assembly, or a subclass, can use.</summary>
public class Vault
{
    /// <summary>Is not inherited in another assembly.</summary>
    internal int Code = 1;

    /// <summary>Is raised by nothing.</summary>
#pragma warning disable CS0067
    protected event Action? Opened;
#pragma warning restore CS0067

    /// <summary>Is not inherited in another assembly.</summary>
    internal string Lock { get; } = "Vault.Lock";

    /// <summary>Uses the members that a subclass in another assembly does not see.</summary>
    public string Open() => $"{Code} {Lock} {Key()} {Turn(2)} {Hide()}";

    /// <summary>Can be hidden in another assembly, and is virtual only in this one.</summary>
    internal virtual string Key() => "Vault.Key";

    /// <summary>Can be hidden outside of this assembly.</summary>
    private protected virtual string Turn(int times) => $"Vault.Turn {times}";

    private string Hide() => "Vault.Hide";
}

/// <summary>A class with members that its subclasses override in a generic class, which a program cannot name yet.</summary>
public abstract class Device
{
    /// <summary>Must be implemented.</summary>
    public abstract int Volts { get; set; }

    /// <summary>Gets or sets the level.</summary>
    public virtual int Level { get; set; } = 1;

    /// <summary>Must be implemented too.</summary>
    public abstract string Start();

    /// <summary>Has a default value.</summary>
    public virtual string Stop(int delay = 2) => $"Device.Stop {delay}";

    /// <summary>Is overridden only by the generic class.</summary>
    public virtual string Label() => "Device.Label";

    /// <summary>Is not overridden.</summary>
    public virtual string Brand() => "Device.Brand";
}

/// <summary>Overrides the members of <see cref="Device"/>.</summary>
public class Machine<T> : Device
{
    /// <inheritdoc/>
    public override int Volts { get; set; } = 230;

    /// <inheritdoc/>
    public override int Level { get => base.Level + 10; set => base.Level = value * 2; }

    /// <inheritdoc/>
    public override string Start() => "Machine.Start";

    /// <inheritdoc/>
    public override string Stop(int delay = 3) => $"Machine.Stop {delay}";

    /// <inheritdoc/>
    public override string Label() => "Machine.Label";
}

/// <summary>Overrides some members again, of <c>Level</c> only the getter.</summary>
public class Radio : Machine<int>
{
    /// <inheritdoc/>
    public override int Level => base.Level + 100;

    /// <inheritdoc/>
    public override string Start() => "Radio.Start";

    /// <inheritdoc/>
    public override string Stop(int delay = 4) => $"Radio.Stop {delay}";
}

/// <summary>A class with members that a generic class overrides or hides.</summary>
public class Socket
{
    /// <summary>Is overridden.</summary>
    public virtual string Plug => "Socket.Plug";

    /// <summary>Is overridden.</summary>
    public virtual string Open() => "Socket.Open";

    /// <summary>Is overridden, and has no default value.</summary>
    public virtual string Send(int count) => $"Socket.Send {count}";

    /// <summary>Is hidden.</summary>
    public string Close() => "Socket.Close";

    /// <summary>Is hidden, and not overridden.</summary>
    public virtual string Test() => "Socket.Test";
}

/// <summary>A generic class with members of its own, which a program cannot name yet.</summary>
/// <typeparam name="T">The type in some signatures.</typeparam>
public class Cable<T> : Socket
{
    /// <inheritdoc/>
    public override string Plug => "Cable.Plug";

    /// <summary>Is virtual.</summary>
    public virtual int Width { get; set; } = 2;

    /// <summary>Is not virtual.</summary>
    public int Length => 3;

    /// <summary>Has the type parameter as its type.</summary>
    public virtual T? Core => default;

    /// <inheritdoc/>
    public override string Open() => "Cable.Open";

    /// <inheritdoc/>
    public override string Send(int count) => $"Cable.Send {count}";

    /// <summary>Is not virtual.</summary>
    public new string Close() => "Cable.Close";

    /// <summary>Is virtual, and overrides nothing.</summary>
    public new virtual string Test() => "Cable.Test";

    /// <summary>Takes the type parameter.</summary>
    public virtual string Wrap(T value) => $"Cable.Wrap {value}";

    /// <summary>Has a constructed type.</summary>
    public virtual Collections.Generic.List<T> Strands() => [];

    /// <summary>May return null.</summary>
    public virtual string? Tag() => null;
}

/// <summary>Inherits every member from a generic class.</summary>
public class Wire : Cable<int>;

/// <summary>Inherits a member that may be null, unlike with a value type.</summary>
public class Rope : Cable<string>;

/// <summary>A class with a method that a generic class hides.</summary>
public class Tray
{
    /// <summary>Is hidden, and not overridden.</summary>
    public virtual string Pick(int item) => $"Tray {item}";
}

/// <summary>Has members whose parameters depend on the type argument.</summary>
/// <typeparam name="T">The type of an item.</typeparam>
public class Rack<T> : Tray
{
    /// <summary>Hides the one of the base class for one type argument.</summary>
    public virtual string Pick(T item) => $"Rack.Pick {item}";

    /// <summary>Is overridden for one type argument.</summary>
    public virtual string Take(T item) => $"Rack.Take {item}";

    /// <summary>Has the same parameters as the next one for one type argument.</summary>
    public virtual string Store(int item) => $"Rack.Store {item}";

    /// <summary>Has the same parameters as the one before for one type argument.</summary>
    public virtual string Store(T item) => $"Rack.Store any {item}";
}

/// <summary>Has overloads that only their return types tell apart for one type argument.</summary>
/// <typeparam name="T">The type of an item.</typeparam>
public class Tally<T>
{
    /// <summary>Counts from the item.</summary>
    public virtual int Count(int item) => item + 1;

    /// <summary>Has another return type.</summary>
    public virtual string Count(T item) => $"Tally {item}";
}

/// <summary>Inherits overloads with the same parameters.</summary>
public class IntTally : Tally<int>;

/// <summary>Gives its base class another type argument than its first.</summary>
/// <typeparam name="TFirst">Not used.</typeparam>
/// <typeparam name="TSecond">The type of an item.</typeparam>
public class Shelf<TFirst, TSecond> : Rack<TSecond>;

/// <summary>Overrides methods for the type arguments.</summary>
public class Board : Shelf<string, int>
{
    /// <summary>Is an overload.</summary>
    public virtual string Take(string item) => $"Board.Take text {item}";

    /// <inheritdoc/>
    public override string Take(int item) => $"Board.Take {item}";
}

/// <summary>Overrides methods in a generic class again.</summary>
/// <typeparam name="T">Not used.</typeparam>
public class Plank<T> : Board
{
    /// <inheritdoc/>
    public override string Take(string item) => $"Plank.Take text {item}";

    /// <inheritdoc/>
    public override string Take(int item) => $"Plank.Take {item}";

    /// <inheritdoc/>
    public override string Pick(int item) => $"Plank.Pick {item}";
}

/// <summary>Inherits from several generic classes.</summary>
public class Desk : Plank<string>;

/// <summary>Overrides only the getter of a property.</summary>
public class WideWire : Cable<int>
{
    /// <inheritdoc/>
    public override int Width => base.Width * 10;
}

/// <summary>A class with members that have the names of their types.</summary>
public class Edition
{
    /// <summary>May be null.</summary>
    public Version? Version { get; set; }

    /// <summary>Gets or sets the day.</summary>
    public DayOfWeek DayOfWeek { get; set; } = DayOfWeek.Monday;

    /// <summary>Is static and has a type with static members.</summary>
    public static Gauge Gauge { get; set; } = new();

    /// <summary>Has a type that is not supported yet.</summary>
    public DateTime? DateTime => null;

    /// <summary>Can be used only by subclasses.</summary>
    protected Guid Guid { get; } = Guid.NewGuid();

    /// <summary>Can be used only by subclasses, and does not have the type of its name.</summary>
    protected int Random { get; } = 4;
}

/// <summary>A class with members that <see cref="LatePress"/> hides.</summary>
public class Press
{
    /// <summary>Is hidden by a type.</summary>
    public int Proof => 10;

    /// <summary>Is hidden by an event.</summary>
    public int Rolled => 20;

    /// <summary>Is hidden by a type.</summary>
    public string Sheet() => "Press";

    /// <summary>Is hidden by a static property.</summary>
    public string Roller() => "Press";
}

/// <summary>A class that hides what it inherits with members of other kinds, and has a generic type.</summary>
public class LatePress : Press
{
    /// <summary>Hides the property.</summary>
    public new class Proof;

    /// <summary>Hides the property.</summary>
    public new event Action? Rolled { add { } remove { } }

    /// <summary>Hides the method.</summary>
    public new class Sheet;

    /// <summary>Hides the method.</summary>
    public new static int Roller => 3;

    /// <summary>Hides nothing.</summary>
    public event Action? Folded { add { } remove { } }

    /// <summary>Has the name of a type of the namespace.</summary>
    public class Gauge<T>;
}

/// <summary>A class that hides an inherited property with a type.</summary>
public class Reprint : Edition
{
    /// <summary>Hides the property.</summary>
    public new class DayOfWeek
    {
        /// <summary>Gets a text.</summary>
        public static string Text => "Reprint.DayOfWeek";
    }
}

/// <summary>A class with static methods and others of the same names.</summary>
public class Gauge
{
    /// <summary>The number of gauges read.</summary>
    public static int Count;

    /// <summary>The level.</summary>
    public int Level = 5;

    /// <summary>Is called on a value.</summary>
    public string Read(string text) => $"value {Level} {text}";

    /// <summary>Is called on the type.</summary>
    public static string Read(int number) => $"type {number}";

    /// <summary>Can be used only by subclasses.</summary>
    protected static string Reset() => "reset";
}

/// <summary>A class with members of every kind that only some subclasses can use.</summary>
public class Workshop
{
    /// <summary>A field for subclasses.</summary>
    protected int Tools = 3;

    /// <summary>A struct that a subclass changes in place.</summary>
    protected Corner Corner;

    /// <summary>A constant for subclasses.</summary>
    protected const string Motto = "measure twice";

    /// <summary>A static field for subclasses.</summary>
    protected static int Opened;

    /// <summary>Can be used only by subclasses in its own assembly.</summary>
    private protected int Safe = 1;

    /// <summary>Can be called by subclasses, and in its own assembly.</summary>
    protected internal Workshop(string name) => Name = name;

    /// <summary>Can be called only by subclasses in its own assembly.</summary>
    private protected Workshop() => Name = "";

    /// <summary>Gets the name.</summary>
    public string Name { get; protected internal set; }

    /// <summary>Can be used by subclasses, and in its own assembly.</summary>
    protected internal int Benches { get; set; } = 5;

    /// <summary>Can be overridden by subclasses.</summary>
    protected internal virtual string Build(string what) => $"Workshop builds {what}";

    /// <summary>Gets or sets the level.</summary>
    protected virtual int Level { get; set; } = 1;

    /// <summary>Can be assigned only by subclasses.</summary>
    public virtual int Rank { get; protected set; }

    /// <summary>Can be read only by subclasses.</summary>
    public virtual int Fee { protected get; set; }

    /// <summary>Can be read and assigned by subclasses.</summary>
    protected virtual int this[int index]
    {
        get => index;
        set => Level = index * value;
    }

    /// <summary>Creates some benches.</summary>
    protected static Bench[] Row(int count) => [.. Enumerable.Range(1, count).Select(static size => new Bench(size))];

    /// <summary>Doubles a variable.</summary>
    protected static void Double(ref int value) => value *= 2;

    /// <summary>Can be used only by subclasses in its own assembly.</summary>
    private protected string Hide() => "hidden";

    /// <summary>Can be used only in its own assembly.</summary>
    internal string Count() => $"{Safe} {Hide()}";

    /// <summary>A nested type for subclasses, and for its own assembly.</summary>
    protected internal class Bench(int size)
    {
        /// <summary>Creates one of the usual size.</summary>
        protected Bench()
            : this(1)
        {
        }

        /// <summary>Gets the size.</summary>
        public int Size { get; } = size;
    }

    /// <summary>A nested type for subclasses in its own assembly.</summary>
    private protected class Drawer;
}

/// <summary>A class that overrides members for subclasses, some of them only in part.</summary>
public class Garage(string name) : Workshop(name)
{
    /// <inheritdoc/>
    protected internal override string Build(string what) => $"Garage builds {what}";

    /// <inheritdoc/>
    protected override int Level { get => base.Level + 100; }

    /// <inheritdoc/>
    protected override int this[int index] { get => base[index] + 200; }

    /// <inheritdoc/>
    public override int Rank => base.Rank + 1;

    /// <inheritdoc/>
    public override int Fee { protected get => base.Fee + 1; set => base.Fee = value; }
}

/// <summary>A class with arrays of a struct that only subclasses can use.</summary>
public class Dresser
{
    /// <summary>Can be used only by subclasses.</summary>
    protected struct Drawer;

    /// <summary>Returns drawers.</summary>
    protected Drawer[] Drawers() => [new()];

    /// <summary>Returns drawers, some of which are missing.</summary>
    protected Drawer?[] DrawersOrNull() => [new(), null];

    /// <summary>Returns rows of drawers, some of which are missing.</summary>
    protected Drawer?[][] RowsOrNull() => [[new(), null]];
}

/// <summary>A class whose indexers only its own assembly can use.</summary>
public class Locker
{
    /// <summary>Can be used only in the class.</summary>
    private int this[string key] => key.Length;

    /// <summary>Can be used only by subclasses in its own assembly.</summary>
    private protected int this[int index] => this["a"] + index;
}

/// <summary>An interface with a default member that a program cannot use yet.</summary>
public interface ICounts
{
    /// <summary>Takes a list.</summary>
    string Reckon(int start, List<int> counts) => "ICounts";
}

/// <summary>A class with methods that a program cannot use, or not yet.</summary>
public class Abacus
{
    /// <summary>Takes an array with two dimensions.</summary>
    public string Fill(int start, int[,] beads) => "Abacus";

    /// <summary>Is static.</summary>
    public static string Total(List<int> rows) => "Abacus";

    /// <summary>Takes a list.</summary>
    public string Shift(int row, List<int> beads) => "Abacus";

    /// <summary>Takes an array with two dimensions.</summary>
    public string Shift(int[,] beads) => "Abacus";
}
