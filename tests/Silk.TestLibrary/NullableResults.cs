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

/// <summary>Has a property that can be assigned and may be null.</summary>
public interface IOpenStore
{
    /// <summary>Gets or sets a text.</summary>
    string? Item { get; set; }
}

/// <summary>Uses the interfaces as C# does.</summary>
public static class Donors
{
    /// <summary>Gets what the donor gives.</summary>
    public static string Read(IDonor donor) => $"{donor.Give() ?? "null"} {donor.Gift ?? "null"}";
}

// The C# compiler only warns that the nulls of the classes differ from those of the interfaces.
#pragma warning disable CS8764, CS8766, CS8767, CS8768
/// <summary>Implements the interface explicitly with members that are never null.</summary>
public class SecretSureDonor : IDonor
{
    /// <inheritdoc cref="IDonor.Give"/>
    public virtual string? Give() => null;

    string IDonor.Give() => "SecretSureDonor";

    /// <inheritdoc cref="IDonor.Gift"/>
    public virtual string? Gift => null;

    string IDonor.Gift => "SecretSureDonor";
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

/// <summary>Implements one accessor of the interface explicitly, and the other with one that only calls the public one.</summary>
public class HalfStore : IStore
{
    /// <inheritdoc cref="IStore.Item"/>
    public virtual string? Item { get; set; }

    string? IStore.Item { get => Item; set => Item = $"{value}!"; }
}

/// <summary>Takes null only through the interface.</summary>
public class HalfOpenStore : IOpenStore
{
    /// <inheritdoc cref="IOpenStore.Item"/>
    public virtual string Item { get; set; } = "";

    string? IOpenStore.Item { get => Item; set => Item = value ?? "HalfOpenStore"; }
}

#pragma warning restore CS8764, CS8766, CS8767, CS8768
