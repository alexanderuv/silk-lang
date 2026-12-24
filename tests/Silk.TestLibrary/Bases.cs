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
