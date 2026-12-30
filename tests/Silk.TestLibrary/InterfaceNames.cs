namespace System;

/// <summary>An interface with nested types.</summary>
public interface ICupboard
{
    /// <summary>Is a class.</summary>
    public class Drawer
    {
        /// <summary>Is static.</summary>
        public static int Size => 7;

        /// <summary>Is not static.</summary>
        public int Depth { get; set; } = 5;
    }

    /// <summary>Is a class that can be extended.</summary>
    public class Shelf
    {
        /// <summary>Can be overridden.</summary>
        public virtual string Describe() => "Shelf";
    }

    /// <summary>Is an interface.</summary>
    public interface ILock
    {
        /// <summary>Has a body.</summary>
        string Turn() => "ILock";
    }

    /// <summary>Is an enum.</summary>
    public enum Wood
    {
        /// <summary>Is the first.</summary>
        Oak,

        /// <summary>Is the last.</summary>
        Pine,
    }

    /// <summary>Is generic.</summary>
    /// <typeparam name="T">Is not used.</typeparam>
    public class Pouch<T>;

    /// <summary>Is not public.</summary>
    internal class Niche;
}

/// <summary>An interface that extends the one with the types.</summary>
public interface ITallCupboard : ICupboard;

/// <summary>An unrelated interface with a type that <see cref="ICupboard"/> has too.</summary>
public interface IBureau
{
    /// <summary>Is another class than that of <see cref="ICupboard"/>.</summary>
    public class Drawer;
}

/// <summary>An interface that has two types of one name.</summary>
public interface IBureauCupboard : ICupboard, IBureau;

/// <summary>An interface that hides a type with another one.</summary>
public interface INewCupboard : ICupboard
{
    /// <summary>Hides the one of <see cref="ICupboard"/>.</summary>
    public new class Drawer
    {
        /// <summary>Is static.</summary>
        public static int Size => 70;
    }
}

/// <summary>An interface that hides a type with a method.</summary>
public interface IOpenCupboard : ICupboard
{
    /// <summary>Hides the one of <see cref="ICupboard"/>.</summary>
    new int Drawer() => 3;

    /// <summary>Hides the one of <see cref="ICupboard"/> in Silk, but not in C#.</summary>
    int Pouch() => 4;
}

/// <summary>An unrelated interface with members that are not static and have the names of types of <see cref="ICupboard"/>.</summary>
public interface IChest
{
    /// <summary>Has the name of a class.</summary>
    int Drawer => 46;

    /// <summary>Has the name of a generic class.</summary>
    int Pouch => 47;

    /// <summary>Has the name of an enum.</summary>
    int Wood() => 48;
}

/// <summary>An interface that has the types first.</summary>
public interface ICupboardChest : ICupboard, IChest;

/// <summary>An interface that has the types last.</summary>
public interface IChestCupboard : IChest, ICupboard;

/// <summary>A class with a nested interface.</summary>
public class Closet
{
    /// <summary>Is an interface.</summary>
    public interface ILock
    {
        /// <summary>Has a body.</summary>
        string Turn() => "Closet.ILock";
    }

    /// <summary>Can be used only by subclasses.</summary>
    protected interface IHinge
    {
        /// <summary>Is an event.</summary>
        event Action Creaked { add { } remove { } }

        /// <summary>Has a body.</summary>
        string Swing() => "Closet.IHinge";
    }
}

/// <summary>An unrelated interface with static members that have the names of types of <see cref="ICupboard"/>.</summary>
public interface IStaticChest
{
    /// <summary>Is static.</summary>
    static int Drawer => 44;

    /// <summary>Is static.</summary>
    static string Shelf(int number) => $"IStaticChest {number}";

    internal static string Shelf() => Shelf(0);

    /// <summary>Is static.</summary>
    static int Pouch() => 45;
}

/// <summary>An interface that has the static members first and the types last.</summary>
public interface IStaticChestCupboard : IStaticChest, ICupboard;

/// <summary>An interface with members that no other type can use.</summary>
public interface ISafe
{
    /// <summary>Is protected.</summary>
    protected static int Heft => 1;

    internal int Dials => Code;

    private int Code => 1;

    /// <summary>Is protected.</summary>
    protected void Shut()
    {
    }

    internal void Open() => Spin();

    private int Spin() => 1;

    /// <summary>Is static.</summary>
    protected static void Lean(int by)
    {
    }

    /// <summary>Is not static.</summary>
    protected void Lean()
    {
    }

    /// <summary>Is not static.</summary>
    protected void Tilt()
    {
    }

    /// <summary>Is static.</summary>
    protected static void Tilt(int by)
    {
    }

    /// <summary>Is protected.</summary>
    protected class Bolt;
}

/// <summary>An interface with events.</summary>
public interface IBell
{
    /// <summary>Is static.</summary>
    static event Action Tested { add { } remove { } }

    /// <summary>Is not static.</summary>
    event Action Rung { add { } remove { } }
}

/// <summary>An interface with a property that is not static.</summary>
public interface IScore
{
    /// <summary>Is hidden.</summary>
    int Points => 1;
}

/// <summary>An interface that hides the property with a method.</summary>
public interface IMethodScore : IScore
{
    /// <summary>Hides the one of <see cref="IScore"/>.</summary>
    new int Points() => 2;
}

/// <summary>An interface that hides the property with an event.</summary>
public interface IEventScore : IScore
{
    /// <summary>Hides the one of <see cref="IScore"/>.</summary>
    new event Action Points { add { } remove { } }
}

/// <summary>An unrelated interface with a static property.</summary>
public interface IStaticScore
{
    /// <summary>Has the name of the method of <see cref="IMethodScore"/>.</summary>
    static int Points => 10;
}

/// <summary>An interface that hides the static property with a method.</summary>
public interface IStaticMethodScore : IStaticScore
{
    /// <summary>Hides the one of <see cref="IStaticScore"/>.</summary>
    new static int Points() => 20;
}

/// <summary>An interface that hides the method with a static property.</summary>
public interface ILateScore : IMethodScore
{
    /// <summary>Hides the one of <see cref="IMethodScore"/>.</summary>
    new static int Points => 30;
}

/// <summary>An interface that hides the method with a type.</summary>
public interface INestedScore : IMethodScore
{
    /// <summary>Hides the one of <see cref="IMethodScore"/>.</summary>
    new class Points;
}

/// <summary>An interface that hides the method with a static event.</summary>
public interface IStaticEventScore : IMethodScore
{
    /// <summary>Hides the one of <see cref="IMethodScore"/>.</summary>
    new static event Action Points { add { } remove { } }
}

/// <summary>An unrelated interface with a property whose type Silk does not support.</summary>
public interface IPointerScore
{
    /// <summary>Has the name of the property of <see cref="IScore"/>.</summary>
    unsafe int* Points => null;
}

/// <summary>An interface that has a static property and a method that is not static.</summary>
public interface IBothScores : IStaticScore, IMethodScore;

/// <summary>An interface that has a static method and a property that is not static.</summary>
public interface IMixedScores : IStaticMethodScore, IScore;
