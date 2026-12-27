namespace System;

/// <summary>An interface that classes and a struct implement.</summary>
public interface INamed
{
    /// <summary>Gets the name.</summary>
    string Name { get; }
}

/// <summary>An interface that extends another.</summary>
public interface IRanked : INamed
{
    /// <summary>Gets the rank.</summary>
    int Rank { get; }
}

/// <summary>A base class that implements an interface.</summary>
public class Piece : INamed
{
    /// <inheritdoc/>
    public virtual string Name => nameof(Piece);
}

/// <summary>A derived class, which has the interface of its base class.</summary>
public sealed class Pawn : Piece
{
    /// <inheritdoc/>
    public override string Name => nameof(Pawn);
}

/// <summary>Another derived class, with an interface of its own.</summary>
public sealed class Queen : Piece, IRanked
{
    /// <inheritdoc/>
    public override string Name => nameof(Queen);

    /// <inheritdoc/>
    public int Rank => 9;
}

/// <summary>A struct that implements an interface.</summary>
/// <param name="rank">Its rank.</param>
public struct Marker(int rank) : IRanked
{
    /// <inheritdoc/>
    public readonly string Name => nameof(Marker);

    /// <inheritdoc/>
    public int Rank { get; set; } = rank;
}

/// <summary>Members that take values of base types.</summary>
public static class Upcasts
{
    /// <summary>A field of type <c>Any</c>.</summary>
    public static object Value = "none";

    /// <summary>A property of an interface type.</summary>
    public static INamed Named { get; set; } = new Piece();

    /// <summary>A constant of type <c>NInt</c>.</summary>
    public const nint Native = -7;

    /// <summary>A constant of type <c>NUInt</c> that no <c>Int</c> holds.</summary>
    public const nuint UnsignedNative = uint.MaxValue;

    /// <summary>Returns the name of the type of the object it is given.</summary>
    public static string TypeOf(object value) => value.GetType().Name;

    /// <summary>Returns null, although it says that it does not.</summary>
    public static object Missing() => null!;

#nullable disable
    /// <summary>Returns null as a more specific type, without saying so.</summary>
    public static Pawn MissingPawn() => null;
#nullable restore

    /// <summary>Takes any object.</summary>
    public static string Choose(object value) => $"object {value.GetType().Name}";

    /// <summary>Takes a piece.</summary>
    public static string Choose(Piece piece) => $"piece {piece.Name}";

    /// <summary>Takes a wide integer.</summary>
    public static string Choose(long value) => $"long {value}";

    /// <summary>Takes one interface that a <see cref="Queen"/> has.</summary>
    public static string Tie(IRanked value) => $"ranked {value.Name}";

    /// <summary>Takes a base class that a <see cref="Queen"/> has, which is no subtype of the interface.</summary>
    public static string Tie(Piece value) => $"piece {value.Name}";

    /// <summary>Takes a <c>Double</c>.</summary>
    public static string TakesDouble(double value) => value.ToString(Globalization.CultureInfo.InvariantCulture);
}
