using System.Diagnostics.CodeAnalysis;

namespace System;

/// <summary>Has members that are never null.</summary>
public interface IDonor
{
    /// <summary>Gives a text.</summary>
    string Give();

    /// <summary>Gets a text.</summary>
    string Gift { get; }
}

/// <summary>Has the same members, which may be null.</summary>
public interface INullableDonor
{
    /// <summary>Gives a text.</summary>
    string? Give();

    /// <summary>Gets a text.</summary>
    string? Gift { get; }
}

/// <summary>Has bodies for the members of another interface.</summary>
public interface IBornDonor : IDonor
{
    string IDonor.Give() => "IBornDonor";

    string IDonor.Gift => "IBornDonor";
}

/// <summary>Has members that are never null, and bodies for them.</summary>
public interface IDefaultDonor
{
    /// <summary>Gives a text.</summary>
    string Give() => "IDefaultDonor";

    /// <summary>Gets a text.</summary>
    string Gift => "IDefaultDonor";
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

    /// <summary>Gets what the donor gives.</summary>
    public static string ReadDefault(IDefaultDonor donor) => $"{donor.Give() ?? "null"} {donor.Gift ?? "null"}";
}

// The C# compiler only warns that the nulls of the classes differ from those of the interfaces.
#pragma warning disable CS8764, CS8766, CS8767, CS8768
/// <summary>Implements the interface with members that may be null.</summary>
public class Donor : IDonor
{
    /// <inheritdoc cref="IDonor.Give"/>
    public virtual string? Give() => null;

    /// <inheritdoc cref="IDonor.Gift"/>
    public virtual string? Gift => null;
}

/// <summary>Implements the interface with members that no class can override.</summary>
public class FinalDonor : IDonor
{
    /// <inheritdoc/>
    public string? Give() => null;

    /// <inheritdoc/>
    public string? Gift => null;
}

#nullable disable
/// <summary>Says nothing about null.</summary>
public class LooseDonor : IDonor, IDefaultDonor
{
    /// <inheritdoc/>
    public virtual string Give() => null;

    /// <inheritdoc/>
    public virtual string Gift => null;
}
#nullable restore

/// <summary>Says only with attributes that its members may be null.</summary>
public class MarkedDonor : IDonor
{
    /// <inheritdoc/>
    [return: MaybeNull]
    public virtual string Give() => null;

    /// <inheritdoc/>
    [MaybeNull]
    public virtual string Gift => null;
}

/// <summary>Implements the interface explicitly with members that only call the public ones.</summary>
public class RelayingDonor : IDonor
{
    /// <inheritdoc cref="IDonor.Give"/>
    public virtual string? Give() => null;

    string? IDonor.Give() => Give();

    /// <inheritdoc cref="IDonor.Gift"/>
    public virtual string? Gift => null;

    string? IDonor.Gift => Gift;
}

/// <summary>Implements the interface explicitly with members that only call others that no class can override.</summary>
public class FinalRelayingDonor : IDonor
{
    /// <inheritdoc cref="IDonor.Give"/>
    public string? Give() => null;

    string? IDonor.Give() => Give();

    /// <inheritdoc cref="IDonor.Gift"/>
    public string? Gift => null;

    string? IDonor.Gift => Gift;
}

/// <summary>Inherits a body for each member of the interface, and has public ones that may be null.</summary>
public class BornDonor : IBornDonor
{
    /// <inheritdoc cref="IDonor.Give"/>
    public virtual string? Give() => null;

    /// <inheritdoc cref="IDonor.Gift"/>
    public virtual string? Gift => null;
}

/// <summary>Has members that a program cannot use from outside and that may be null.</summary>
public class ShyDonor
{
    /// <inheritdoc cref="IDonor.Give"/>
    protected virtual string? Give() => null;

    /// <inheritdoc cref="IDonor.Gift"/>
    protected virtual string? Gift => null;
}

/// <summary>Has members of another type that may be null.</summary>
public class VagueDonor
{
    /// <inheritdoc cref="IDonor.Give"/>
    public virtual object? Give() => null;

    /// <inheritdoc cref="IDonor.Gift"/>
    public virtual object? Gift => null;
}

/// <summary>Implements the interface with members that are never null.</summary>
public class SureDonor : IDonor
{
    /// <inheritdoc/>
    public virtual string Give() => "SureDonor";

    /// <inheritdoc/>
    public virtual string Gift => "SureDonor";
}

/// <summary>Overrides the members with others that may be null.</summary>
public class SpentDonor : SureDonor
{
    /// <inheritdoc/>
    public override string? Give() => null;

    /// <inheritdoc/>
    public override string? Gift => null;
}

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

/// <summary>Has the members, which no class can override, but not the interface.</summary>
public class FinalStranger
{
    /// <inheritdoc cref="IDonor.Give"/>
    public string? Give() => null;

    /// <inheritdoc cref="IDonor.Gift"/>
    public string? Gift => null;
}

/// <summary>Says only with attributes that its members are never null.</summary>
public class MarkedSureDonor : IDonor
{
    /// <inheritdoc/>
    [return: NotNull]
    public virtual string? Give() => "MarkedSureDonor";

    /// <inheritdoc/>
    [NotNull]
    public virtual string? Gift => "MarkedSureDonor";
}

/// <summary>Hides the members with others that may be null, which implement nothing.</summary>
public class WornDonor : SureDonor
{
    /// <inheritdoc cref="IDonor.Give"/>
    public new virtual string? Give() => null;

    /// <inheritdoc cref="IDonor.Gift"/>
    public new virtual string? Gift => null;
}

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

/// <summary>Implements the interface with a property that may be null.</summary>
public class Store : IStore
{
    /// <inheritdoc/>
    public virtual string? Item { get; set; }
}

/// <summary>Has the property, but not the interface.</summary>
public class StrangeStore
{
    /// <inheritdoc cref="IStore.Item"/>
    public virtual string? Item { get; set; }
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

/// <summary>Has a property that cannot be assigned and may be null.</summary>
public class LockedStore
{
    /// <inheritdoc cref="IStore.Item"/>
    public virtual string? Item => null;
}

/// <summary>Has a property that takes null but is never null.</summary>
public class ForgivingStore : IStore
{
    /// <inheritdoc/>
    [AllowNull]
    public virtual string Item { get => field ?? "ForgivingStore"; set; }
}
#pragma warning restore CS8764, CS8766, CS8767, CS8768
