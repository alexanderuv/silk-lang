namespace System;

/// <summary>An interface with a property that holds a struct.</summary>
public interface IFramed
{
    /// <summary>A struct.</summary>
    Area Area { get; set; }

    /// <summary>A struct in a static property.</summary>
    static Area Shared { get; set; }
}

/// <summary>Another interface with the property.</summary>
public interface IBordered
{
    /// <summary>A struct.</summary>
    Area Area { get; set; }

    /// <summary>A struct in a static property.</summary>
    static Area Shared { get; set; }
}

/// <summary>An interface that extends the other one.</summary>
public interface IRoundBordered : IBordered;

/// <summary>A class with properties that hold structs and print when they are used.</summary>
/// <param name="name">The name, which the accessors print.</param>
public class Pane(string name) : IFramed
{
    private Area _area;
    private static Area s_shared;

    /// <summary>A struct.</summary>
    public virtual Area Area
    {
        get
        {
            Console.WriteLine($"get {name}.Area");
            return _area;
        }

        set
        {
            Console.WriteLine($"set {name}.Area {value}");
            _area = value;
        }
    }

    /// <summary>A struct in a static property.</summary>
    public static Area Shared
    {
        get
        {
            Console.WriteLine("get Shared");
            return s_shared;
        }

        set
        {
            Console.WriteLine($"set Shared {value}");
            s_shared = value;
        }
    }

    /// <summary>The object itself, which is not said to be the same one each time.</summary>
    public Pane Self
    {
        get
        {
            Console.WriteLine($"get {name}.Self");
            return this;
        }
    }

    /// <summary>A struct whose setter is obsolete.</summary>
    public Area Old
    {
        get;

        [Obsolete("Do not set it.")]
        set;
    }

    /// <summary>An obsolete struct.</summary>
    [Obsolete("Use Area.")]
    public Area Older { get; set; }

    /// <summary>A struct that refers to the object and never changes, in a property without a setter.</summary>
    public Handle Handle => new(this);

    /// <summary>The area, without printing anything.</summary>
    public override string ToString() => _area.ToString();
}

/// <summary>A class that overrides the property.</summary>
/// <param name="name">The name, which the accessors print.</param>
public class SubPane(string name) : Pane(name)
{
    /// <inheritdoc/>
    public override Area Area
    {
        get => base.Area;
        set => base.Area = value;
    }
}

/// <summary>A class that implements the property for one interface and has another one for the other.</summary>
/// <param name="name">The name, which the accessors print.</param>
public class BorderedPane(string name) : Pane(name), IBordered
{
    private readonly Pane _border = new("border");

    /// <inheritdoc/>
    Area IBordered.Area
    {
        get => _border.Area;
        set => _border.Area = value;
    }
}

/// <summary>A class that lists the interface again, and inherits its implementation.</summary>
/// <param name="name">The name, which the accessors print.</param>
public class RelistingPane(string name) : BorderedPane(name), IBordered;

/// <summary>A class that lists an interface which extends the other one, and inherits the implementation of that.</summary>
/// <param name="name">The name, which the accessors print.</param>
public class RoundPane(string name) : BorderedPane(name), IRoundBordered;

/// <summary>A class that implements the property for both interfaces with the one that it inherits.</summary>
/// <param name="name">The name, which the accessors print.</param>
public class SharingPane(string name) : Pane(name), IBordered;

/// <summary>A class with the property only for the interface.</summary>
public class Border : IBordered
{
    private Area _area;

    /// <inheritdoc/>
    Area IBordered.Area
    {
        get => _area;
        set => _area = value;
    }
}

/// <summary>A class that hides the property, which the interface still has.</summary>
/// <param name="name">The name, which the accessors print.</param>
public class HidingPane(string name) : Pane(name)
{
    private readonly Pane _own = new("own");

    /// <summary>Another struct.</summary>
    public new Area Area
    {
        get => _own.Area;
        set => _own.Area = value;
    }
}

/// <summary>A class that hides the property and implements that of the interface again.</summary>
/// <param name="name">The name, which the accessors print.</param>
public class ReframedPane(string name) : HidingPane(name), IFramed;

/// <summary>A struct with fields, and with properties that hold a struct and print when they are used.</summary>
public struct Area
{
    /// <summary>A field.</summary>
    public int X;

    /// <summary>Another field.</summary>
    public int Y;

    /// <summary>A field that holds a struct.</summary>
    public Spot Center;

    /// <summary>A field of a class type, which does not say that it may be null.</summary>
#nullable disable
    public Fields Owner;
#nullable restore

    private Spot _corner;
    private int _reads;

    /// <summary>A property that holds a struct.</summary>
    public Spot Corner
    {
        readonly get
        {
            Console.WriteLine("get Corner");
            return _corner;
        }

        set
        {
            Console.WriteLine($"set Corner {value.X}");
            _corner = value;
        }
    }

    /// <summary>Has a getter that changes the struct, which C# metadata does not say.</summary>
    public int Counted
    {
        get => ++_reads;
        set => _reads = value;
    }

    /// <summary>A property that holds a struct, whose getter changes this one, which C# metadata does not say.</summary>
    public Spot CountedCorner
    {
        get
        {
            _reads++;
            return _corner;
        }

        set => _corner = value;
    }

    /// <summary>How often a getter that counts has run.</summary>
    public readonly int Reads => _reads;

    /// <summary>Changes the struct, which C# metadata does not say.</summary>
    public int Grow(int by) => X += by;

    /// <summary>The fields and the corner.</summary>
    public override readonly string ToString() => $"{X} {Y} {Center.X} {_corner.X}";
}

/// <summary>A struct that never changes. Its setters change the object that it refers to.</summary>
/// <param name="pane">The object.</param>
public readonly struct Handle(Pane pane)
{
    /// <summary>The area of the object.</summary>
    public Area Area
    {
        get => pane.Area;
        set => pane.Area = value;
    }
}

/// <summary>A struct with a property that holds another.</summary>
public struct Frame
{
    /// <summary>The other struct.</summary>
    public Area Inner { get; set; }
}
