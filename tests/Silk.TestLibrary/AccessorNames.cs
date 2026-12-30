namespace System;

/// <summary>An interface with a default method that is named like a getter.</summary>
public interface IGetsRank
{
    /// <summary>Gets the rank.</summary>
    int get_Rank() => 9;
}

/// <summary>An interface with an abstract method that is named like a getter.</summary>
public interface INeedsRank
{
    /// <summary>Gets the rank.</summary>
    int get_Rank();
}

/// <summary>An interface with a default property.</summary>
public interface IHasRank
{
    /// <summary>Gets the rank.</summary>
    int Rank => 9;
}

/// <summary>An interface that gives the method of another a body.</summary>
public interface ISettlesRank : INeedsRank
{
    int INeedsRank.get_Rank() => 9;
}

/// <summary>An interface that gives the same method another body.</summary>
public interface ISettlesRankToo : INeedsRank
{
    int INeedsRank.get_Rank() => 8;
}

/// <summary>An interface that gives the method of another a second default.</summary>
public interface IGetsRankAgain : IGetsRank
{
    int IGetsRank.get_Rank() => 8;
}

/// <summary>An interface with an abstract method that is named like a getter and returns an object.</summary>
public interface INeedsLabel
{
    /// <summary>Gets the label.</summary>
    object get_Label();
}

/// <summary>An interface that gives the method of another that returns an object a body.</summary>
public interface ISettlesLabel : INeedsLabel
{
    object INeedsLabel.get_Label() => "ISettlesLabel";
}

/// <summary>An interface with an abstract property that returns an object.</summary>
public interface IHasCaption
{
    /// <summary>Gets the caption.</summary>
    object Caption { get; }
}

/// <summary>An interface that gives the property of another that returns an object a body.</summary>
public interface ISettlesCaption : IHasCaption
{
    object IHasCaption.Caption => "ISettlesCaption";
}

/// <summary>An interface with a method that can return null.</summary>
public interface IMayTag
{
    /// <summary>Gets the tag, if there is one.</summary>
    object? GetTag() => null;
}

/// <summary>An interface with a property that can be set.</summary>
public interface INeedsLevel
{
    /// <summary>Gets or sets the level.</summary>
    int Level { get; set; }
}

/// <summary>An interface that gives both accessors a body.</summary>
public interface ISettlesLevel : INeedsLevel
{
    int INeedsLevel.Level
    {
        get => 9;
        set { }
    }
}

/// <summary>An interface with default members that Silk cannot declare.</summary>
public interface IRankExtras
{
    /// <summary>Gets a rank.</summary>
    int this[int index] => 9;

    /// <summary>Is raised when a rank changes.</summary>
    event Action Changed
    {
        add => Console.WriteLine("IRankExtras.Changed");
        remove { }
    }
}

/// <summary>An interface with members that a program cannot use.</summary>
public interface IHiddenRank
{
    /// <summary>Gets the rank.</summary>
    protected int get_Rank() => 9;

    /// <summary>Gets the level.</summary>
    internal int get_Level() => 9;
}

/// <summary>An interface with a method whose type Silk does not have.</summary>
public interface IMayRank
{
    /// <summary>Gets the rank, if there is one.</summary>
    int? get_Rank() => 9;
}

/// <summary>An interface with a method that returns an array.</summary>
public interface IListsRanks
{
    /// <summary>Gets the names of the ranks.</summary>
    string[] get_Names() => ["interface"];
}

/// <summary>A class with a virtual property.</summary>
public class RankProperty
{
    /// <summary>Gets the rank.</summary>
    public virtual int Rank => 1;
}

/// <summary>A class with a property that is not virtual.</summary>
public class FixedRankProperty
{
    /// <summary>Gets the rank.</summary>
    public int Rank => 1;
}

/// <summary>A class with a method that is named like a getter.</summary>
public class RankMethod
{
    /// <summary>Gets the rank.</summary>
    public virtual int get_Rank() => 1;
}

/// <summary>A class with both, the property closer.</summary>
public class RankMethodAndProperty : RankMethod
{
    /// <summary>Gets another rank.</summary>
    public virtual int Rank => 2;
}

/// <summary>A class with both, the method closer and of the type of a type argument.</summary>
public class RankPropertyAndMethodOf<T>(T rank) : RankProperty
{
    /// <summary>Gets another rank.</summary>
    public virtual T get_Rank() => rank;
}

/// <summary>A class with both, the method closer, in a generic base class.</summary>
public class RankPropertyAndMethod() : RankPropertyAndMethodOf<int>(3)
{
    /// <summary>Gets what the method returns.</summary>
    public int Other => get_Rank();
}

/// <summary>A class with methods that are named like the accessors of members that Silk cannot declare.</summary>
public class RankExtraMethods
{
    /// <summary>Gets a rank.</summary>
    public virtual int get_Item(int index) => 1;

    /// <summary>Does nothing.</summary>
    public virtual void add_Changed(Action action)
    {
    }
}

/// <summary>A class that implements the method publicly.</summary>
public class PublicRank : IGetsRank
{
    /// <summary>Gets the rank.</summary>
    public int get_Rank() => 5;
}

/// <summary>A class whose property is named like the method that its base class implements.</summary>
public class PublicRankAndProperty : PublicRank
{
    /// <summary>Gets another rank.</summary>
    public virtual int Rank => 2;
}

/// <summary>A class that implements the method explicitly.</summary>
public class ExplicitRank : INeedsRank
{
    int INeedsRank.get_Rank() => 5;
}

/// <summary>A class that leaves the method to its interface.</summary>
public class DefaultRank : IGetsRank;

/// <summary>An abstract class that leaves the method to its interface.</summary>
public abstract class AbstractDefaultRank : IGetsRank;

/// <summary>An abstract class that leaves the property to its interface.</summary>
public abstract class AbstractDefaultProperty : IHasRank;

/// <summary>An abstract class that leaves an accessor and a method that no program can declare to its interfaces.</summary>
public abstract class AbstractDefaultExtras : IRankExtras, IHiddenRank;

/// <summary>A class for whose members .NET looks again, because its base class is abstract.</summary>
public class BelowAbstractExtras : AbstractDefaultExtras
{
    /// <summary>Gets another rank.</summary>
    public virtual int Rank => 1;

    /// <summary>Gets another level.</summary>
    public virtual int Level => 1;

    /// <summary>Gets a rank.</summary>
    public virtual int get_Item(int index) => 1;
}

/// <summary>A class that leaves an indexer to its interface.</summary>
public class DefaultExtras : IRankExtras;

/// <summary>A class for whose members .NET does not look again, because its base class is not abstract.</summary>
public class BelowDefaultExtras : DefaultExtras
{
    /// <summary>Gets a rank.</summary>
    public virtual int get_Item(int index) => 1;
}

/// <summary>An interface with a default property that has a setter.</summary>
public interface IHasGrade
{
    /// <summary>Gets or sets the grade.</summary>
    int Grade { get => 9; set { } }
}

/// <summary>An abstract class that leaves the property to its interface.</summary>
public abstract class AbstractDefaultGrade : IHasGrade;

/// <summary>An interface with a default property that Silk cannot declare.</summary>
public interface IInitRank
{
    /// <summary>Gets or initializes the rank.</summary>
    int Rank { get => 9; init { } }
}

/// <summary>An abstract class that leaves the property to its interface.</summary>
public abstract class AbstractInitRank : IInitRank;

/// <summary>Uses of these interfaces.</summary>
public static class Ranks
{
    /// <summary>Gets names.</summary>
    public static string[] Names => ["one"];

    /// <summary>Gets names, some of which may be null.</summary>
    public static string?[] NamesOrNull => [null];

    /// <summary>Calls the default method.</summary>
    public static int Get(IGetsRank value) => value.get_Rank();

    /// <summary>Calls the abstract method.</summary>
    public static int GetNeeded(INeedsRank value) => value.get_Rank();

    /// <summary>Uses the indexer.</summary>
    public static int At(IRankExtras value) => value[2];

    /// <summary>Reads the property.</summary>
    public static int Read(IHasRank value) => value.Rank;

    /// <summary>Calls the method that may return null.</summary>
    public static int GetOrZero(IMayRank value) => value.get_Rank() ?? 0;
}
