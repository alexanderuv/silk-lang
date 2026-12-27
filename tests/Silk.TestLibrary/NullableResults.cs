namespace System;

/// <summary>Has members that are never null.</summary>
public interface IDonor
{
    /// <summary>Gives a text.</summary>
    string Give();

    /// <summary>Gets a text.</summary>
    string Gift { get; }
}

/// <summary>Has a property that can be assigned and is never null.</summary>
public interface IStore
{
    /// <summary>Gets or sets a text.</summary>
    string Item { get; set; }
}

/// <summary>Uses the interface as C# does.</summary>
public static class Donors
{
    /// <summary>Gets what the donor gives.</summary>
    public static string Read(IDonor donor) => $"{donor.Give() ?? "null"} {donor.Gift ?? "null"}";
}

// The C# compiler only warns that the nulls of the classes differ from those of the interfaces.
#pragma warning disable CS8764, CS8766, CS8767, CS8768
/// <summary>Implements the interface with members that may be null.</summary>
public class Donor : IDonor
{
    /// <inheritdoc/>
    public virtual string? Give() => null;

    /// <inheritdoc/>
    public virtual string? Gift => null;
}

#nullable disable
/// <summary>Says nothing about null.</summary>
public class LooseDonor : IDonor
{
    /// <inheritdoc/>
    public virtual string Give() => null;

    /// <inheritdoc/>
    public virtual string Gift => null;
}
#nullable restore

/// <summary>Hides the members with others that are never null, which implement nothing.</summary>
public class RenewedDonor : Donor
{
    /// <inheritdoc cref="IDonor.Give"/>
    public new virtual string Give() => "RenewedDonor";

    /// <inheritdoc cref="IDonor.Gift"/>
    public new virtual string Gift => "RenewedDonor";
}

/// <summary>Has the members, but not the interface.</summary>
public class Stranger
{
    /// <inheritdoc cref="IDonor.Give"/>
    public virtual string? Give() => null;

    /// <inheritdoc cref="IDonor.Gift"/>
    public virtual string? Gift => null;
}

/// <summary>Implements the interface with members that are never null.</summary>
public class SureDonor : IDonor
{
    /// <inheritdoc/>
    public virtual string Give() => "SureDonor";

    /// <inheritdoc/>
    public virtual string Gift => "SureDonor";
}

/// <summary>Implements the interface explicitly with members that may be null.</summary>
public class SecretDonor : IDonor
{
    /// <inheritdoc cref="IDonor.Give"/>
    public virtual string Give() => "SecretDonor";

    string? IDonor.Give() => null;

    /// <inheritdoc cref="IDonor.Gift"/>
    public virtual string Gift => "SecretDonor";

    string? IDonor.Gift => null;
}

/// <summary>Says in the explicit implementation that the public members are never null, although they may be.</summary>
public class BoastingDonor : IDonor
{
    /// <inheritdoc cref="IDonor.Give"/>
    public virtual string? Give() => null;

    string IDonor.Give() => Give()!;

    /// <inheritdoc cref="IDonor.Gift"/>
    public virtual string? Gift => null;

    string IDonor.Gift => Gift!;
}

/// <summary>Implements the interface with members of a generic class that may be null here.</summary>
public class GenericDonor : Gifts<string?>, IDonor;

/// <summary>Has members of any type.</summary>
public class Gifts<T>
{
    /// <inheritdoc cref="IDonor.Give"/>
    public virtual T Give() => default!;

    /// <inheritdoc cref="IDonor.Gift"/>
    public virtual T Gift => default!;
}

/// <summary>Takes no null where the interface does, and may return null where that never does.</summary>
public class LooseTagger : ITagger
{
    /// <summary>Tags a text.</summary>
    public virtual string? Tag(string text) => text.Length > 1 ? text : null;
}

/// <summary>Implements the interface with a property that may be null.</summary>
public class Store : IStore
{
    /// <inheritdoc/>
    public virtual string? Item { get; set; }
}

/// <summary>Implements one accessor of the interface explicitly, and the other with one that only calls the public one.</summary>
public class HalfStore : IStore
{
    /// <inheritdoc cref="IStore.Item"/>
    public virtual string? Item { get; set; }

    string? IStore.Item { get => Item; set => Item = $"{value}!"; }
}
#pragma warning restore CS8764, CS8766, CS8767, CS8768
