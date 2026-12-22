namespace System;

/// <summary>A class with operators, one of which has it on the right.</summary>
public class Sum
{
    /// <summary>Adds two sums.</summary>
    public static Sum operator +(Sum left, Sum right) => new();

    /// <summary>Multiplies a number and a sum.</summary>
    public static Sum operator *(double left, Sum right) => right;

    /// <summary>Negates a sum.</summary>
    public static Sum operator -(Sum operand) => operand;
}

/// <summary>A class that inherits operators.</summary>
public sealed class SubSum : Sum;

/// <summary>A class that is ordered, but has no operators.</summary>
/// <param name="grams">What two weights are compared by.</param>
public class Weight(int grams) : IComparable<Weight>
{
    private readonly int _grams = grams;

    /// <inheritdoc/>
    public int CompareTo(Weight? other) => _grams.CompareTo(other?._grams);
}

/// <summary>A class that inherits its order.</summary>
/// <param name="grams">What two weights are compared by.</param>
public sealed class Load(int grams) : Weight(grams);

/// <summary>A generic class with operators and an order.</summary>
/// <typeparam name="T">The type of the unit.</typeparam>
public class Quantity<T> : IComparable<Quantity<T>>
{
    /// <summary>Adds two quantities.</summary>
    public static Quantity<T> operator +(Quantity<T> left, Quantity<T> right) => left;

    /// <summary>Multiplies a quantity by a number of its unit.</summary>
    public static Quantity<T> operator *(Quantity<T> left, T right) => left;

    /// <inheritdoc/>
    public int CompareTo(Quantity<T>? other) => 0;
}

/// <summary>A class with the operators and the order of a constructed type.</summary>
public sealed class Mass : Quantity<int>;

/// <summary>A class whose operators change the object.</summary>
public sealed class Odometer
{
    /// <summary>Gets the count.</summary>
    public int Count { get; private set; }

    /// <summary>Adds to the count.</summary>
    public void operator +=(int count) => Count += count;

    /// <summary>Adds one to the count.</summary>
    public void operator ++() => Count++;
}

/// <summary>An interface with an operator that each implementation defines.</summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
public interface IJoined<TSelf>
    where TSelf : IJoined<TSelf>
{
    /// <summary>Subtracts two values.</summary>
    static abstract TSelf operator -(TSelf left, TSelf right);
}

/// <summary>An interface with an operator.</summary>
public interface IJoinable
{
    /// <summary>Joins two values.</summary>
    static string operator +(IJoinable left, IJoinable right) => $"{left}{right}";
}

/// <summary>A class that does not have the operators of its interfaces.</summary>
public sealed class Joint : IJoinable, IJoined<Joint>
{
    static Joint IJoined<Joint>.operator -(Joint left, Joint right) => left;

    /// <summary>Returns a value as the interface.</summary>
    public static IJoinable Make() => new Joint();
}
