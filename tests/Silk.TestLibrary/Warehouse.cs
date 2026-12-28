using System.Text;

namespace Warehouse;

/// <summary>An interface that a program names with its namespace, as every type here.</summary>
public interface IShelf
{
    /// <summary>Is static.</summary>
    static int Count => 3;

    /// <summary>Is a property.</summary>
    int Size { get; }

    /// <summary>Is a nested class.</summary>
    public class Slot;
}

/// <summary>An unrelated interface with members and a type that <see cref="IShelf"/> has too.</summary>
public interface IRack
{
    /// <summary>Is static.</summary>
    static int Count => 4;

    /// <summary>Is a property.</summary>
    long Size { get; }

    /// <summary>Is another class than that of <see cref="IShelf"/>.</summary>
    public class Slot;
}

/// <summary>An interface with a method that takes null and has a parameter named like a keyword of Silk.</summary>
public interface IPacker
{
    /// <summary>Takes null for <paramref name="text"/>.</summary>
    void Pack(StringBuilder? text, int @object);
}

/// <summary>An interface with a property that is never null.</summary>
public interface ILabeled
{
    /// <summary>Is never null.</summary>
    StringBuilder Label { get; }
}

/// <summary>A class with the members of the interfaces, which differ in what is nullable.</summary>
public class Crate
{
    /// <summary>Takes no null for <paramref name="text"/>.</summary>
    public virtual void Pack(StringBuilder text, int @object)
    {
    }

    /// <summary>May be null.</summary>
    public virtual StringBuilder? Label => null;
}
