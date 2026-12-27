namespace System;

/// <summary>A class whose two <c>Equals</c> print which one was called, and whose operators must not be.</summary>
/// <param name="value">What two coins are compared by.</param>
public class Coin(int value) : IEquatable<Coin>
{
    private readonly int _value = value;

    /// <summary>Throws, because Silk calls <c>Equals</c> instead.</summary>
    public static bool operator ==(Coin? left, Coin? right) => throw new InvalidOperationException("The operator was called.");

    /// <summary>Throws, because Silk calls <c>Equals</c> instead.</summary>
    public static bool operator !=(Coin? left, Coin? right) => throw new InvalidOperationException("The operator was called.");

    /// <inheritdoc/>
    public bool Equals(Coin? other)
    {
        Console.WriteLine("Equals(Coin)");
        return other is not null && _value == other._value;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        Console.WriteLine("Equals(object)");
        return obj is Coin other && _value == other._value;
    }

    /// <inheritdoc/>
    public override int GetHashCode() => _value;
}

/// <summary>A class derived from one that implements <see cref="IEquatable{T}"/> for itself only.</summary>
/// <param name="value">What two coins are compared by.</param>
public sealed class RareCoin(int value) : Coin(value);

/// <summary>A class whose objects equal only themselves, unlike those of a class that extends it.</summary>
public class Strict;

/// <summary>A class whose objects equal every object.</summary>
public sealed class Loose : Strict
{
    /// <inheritdoc/>
    public override bool Equals(object? obj) => true;

    /// <inheritdoc/>
    public override int GetHashCode() => 0;
}

/// <summary>A struct that is compared by the interface, which its other <c>Equals</c> does not agree with.</summary>
/// <param name="number">What two tickets are compared by.</param>
public struct Ticket(int number) : IEquatable<Ticket>
{
    /// <summary>How often a ticket was compared, which comparing it changes.</summary>
    public int Uses;

    private readonly int _number = number;

    bool IEquatable<Ticket>.Equals(Ticket other)
    {
        Uses++;
        return _number == other._number;
    }

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => throw new InvalidOperationException("The ticket was boxed.");

    /// <inheritdoc/>
    public override readonly int GetHashCode() => _number;
}

/// <summary>An interface whose values are compared through it.</summary>
public interface ITagged : IEquatable<ITagged>
{
    /// <summary>Gets what two values are compared by.</summary>
    string Tag { get; }
}

/// <summary>A class that is compared through its interface.</summary>
/// <param name="tag">What two values are compared by.</param>
public class Tagged(string tag) : ITagged
{
    /// <inheritdoc/>
    public string Tag => tag;

    bool IEquatable<ITagged>.Equals(ITagged? other) => other?.Tag == tag;
}

#nullable disable
/// <summary>A class that is compared and ordered without saying anything about null.</summary>
/// <param name="value">What two values are compared by.</param>
public class Weighed(int value) : IComparable
{
    /// <inheritdoc/>
    public override bool Equals(object other) => other is Weighed weighed && weighed.GetHashCode() == value;

    /// <inheritdoc/>
    public override int GetHashCode() => value;

    /// <inheritdoc/>
    public virtual int CompareTo(object other) => value - other.GetHashCode();

    /// <summary>Compares two objects, unlike the method that every object has.</summary>
    public new virtual bool Equals(object left, object right) => false;
}
#nullable restore

/// <summary>A class that keeps its subclasses from comparing their objects in another way.</summary>
public class Settled
{
    /// <inheritdoc/>
    public sealed override bool Equals(object? obj) => obj is Settled;

    /// <inheritdoc/>
    public override int GetHashCode() => 1;
}

/// <summary>A class whose objects are ordered by a method that is not virtual.</summary>
public class Ranking
{
    /// <summary>Compares two values that are not null.</summary>
    public int CompareTo(object other) => 0;
}

/// <summary>An interface whose <c>Equals</c> is not the one that every object has.</summary>
public interface ICountsEqual
{
    /// <summary>Counts what is equal.</summary>
    int Equals(object other);
}

/// <summary>An interface that asks for the <c>Equals</c> that every object has.</summary>
public interface IMatches
{
    /// <summary>Gets whether <paramref name="other"/> is equal.</summary>
    bool Equals(object? other);
}
