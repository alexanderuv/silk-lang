using System.Diagnostics.CodeAnalysis;

namespace System;

/// <summary>Members that hold an array whose elements may be null, and can be assigned.</summary>
public class Playlist
{
    /// <summary>A static property.</summary>
    public static string?[] Genres { get; set; } = [null];

    /// <summary>A static field.</summary>
    public static string?[] Labels = [null];

    /// <summary>A property that may be null too.</summary>
    public string?[]? Guests { get; set; }

    /// <summary>A property that gives no null, but can be assigned one.</summary>
    [AllowNull]
    public string?[] Bonus { get => field ?? [null]; set; }

    /// <summary>An array of arrays.</summary>
    public string?[][] Sides { get; set; } = [[null]];

    /// <summary>An array of arrays, all of which may be null.</summary>
    public string?[]?[]? Discs { get; set; }

    /// <summary>Can be set only while the object is created.</summary>
    public string?[] Tracks { get; init; } = [null];

    /// <summary>Can be overridden.</summary>
    public virtual string?[] Notes { get; set; } = [null];

    /// <summary>A struct with such members.</summary>
    public Sleeve Sleeve { get; set; }

    /// <summary>An indexer whose value is such an array.</summary>
    public string?[] this[int side]
    {
        get => Sides[side];
        set => Sides[side] = value;
    }
}

/// <summary>A struct with a property and a field that hold such arrays.</summary>
public struct Sleeve
{
    /// <summary>A field.</summary>
    public string?[]? Front;

    /// <summary>A property.</summary>
    public string?[]? Back { get; set; }
}

#nullable disable
/// <summary>Says nothing about null.</summary>
public class Mixtape
{
    /// <summary>A property.</summary>
    public string[] Lines { get; set; }

    /// <summary>An array of arrays.</summary>
    public string[][] Sides { get; set; }

    /// <summary>A static field.</summary>
    public static string[] Notes;
}
#nullable restore
