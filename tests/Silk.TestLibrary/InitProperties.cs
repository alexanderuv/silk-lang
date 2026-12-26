namespace System;

/// <summary>A base class with properties that can be set only while the object is created.</summary>
public class Settings
{
    private readonly int[] _slots = [1, 2, 3];
    private readonly int _level = 1;

    /// <summary>Has a value from the class itself.</summary>
    public int Size { get; init; } = 1;

    /// <summary>A struct.</summary>
    public Spot Place { get; init; } = new(1);

    /// <summary>Can be set only by subclasses.</summary>
    public int Depth { get; protected init; } = 1;

    /// <summary>Can be set only by its own assembly.</summary>
    public int Serial { get; internal init; } = 1;

    /// <summary>Has no getter that a program can use.</summary>
    public int Secret { private get; init; } = 1;

    /// <summary>Is hidden by a subclass.</summary>
    public int Width { get; init; } = 1;

    /// <summary>Is overridden by a subclass.</summary>
    public virtual int Level
    {
        get => _level;
        init
        {
            Console.WriteLine($"Settings.Level = {value}");
            _level = value;
        }
    }

    /// <summary>Sets an element.</summary>
    public int this[int index]
    {
        get => _slots[index];
        init => _slots[index] = value;
    }

    /// <summary>Describes the values that a program cannot read.</summary>
    public string Describe() => $"{Secret} {Width}";
}

/// <summary>A class that overrides and hides properties of its base class.</summary>
public class WideSettings : Settings
{
    /// <summary>Writes each value too.</summary>
    public override int Level
    {
        get => base.Level;
        init
        {
            Console.WriteLine($"WideSettings.Level = {value}");
            base.Level = value;
        }
    }

    /// <summary>Hides the one of the base class.</summary>
    public new long Width { get; init; } = 2;
}

/// <summary>An interface with a property that has bodies and can be set only while the object is created.</summary>
public interface IPresetting
{
    /// <summary>Is set nowhere.</summary>
    int Preset
    {
        get => 1;
        init => Console.WriteLine($"IPresetting.Preset = {value}");
    }
}
