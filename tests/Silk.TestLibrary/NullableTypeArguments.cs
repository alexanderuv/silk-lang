using System.Diagnostics.CodeAnalysis;

namespace System;

/// <summary>Has values that are never null.</summary>
public interface IFeed
{
    /// <summary>Gets the first value.</summary>
    string First();

    /// <summary>Gets the last value.</summary>
    string Last { get; }
}

/// <summary>Has values that may be null.</summary>
public interface IGappedFeed
{
    /// <inheritdoc cref="IFeed.First"/>
    string? First();

    /// <inheritdoc cref="IFeed.Last"/>
    string? Last { get; }
}

/// <summary>Has a value that an attribute of the generic class says something about.</summary>
public interface ICheckedFeed
{
    /// <summary>Gets a value that is never null.</summary>
    string Checked();
}

/// <summary>Has an array without nulls as its first value.</summary>
public interface IBatchFeed
{
    /// <summary>Gets the first array.</summary>
    string[] First();
}

/// <summary>Has numbers.</summary>
public interface INumberFeed
{
    /// <summary>Gets the first number.</summary>
    int First();

    /// <summary>Gets an array of numbers.</summary>
    int[] Items();
}

/// <summary>Has numbers that may be missing.</summary>
public interface IGappedNumberFeed
{
    /// <summary>Gets the first number.</summary>
    int? First();

    /// <summary>Gets an array of numbers.</summary>
    int?[] Items();
}

/// <summary>Says nothing itself about null, which its type argument does.</summary>
public class Feed<T>(T value)
{
    /// <inheritdoc cref="IFeed.First"/>
    public virtual T First() => value;

    /// <inheritdoc cref="IFeed.Last"/>
    public virtual T Last => value;

    /// <inheritdoc cref="ICheckedFeed.Checked"/>
    [return: NotNull]
    public virtual T Checked() => value ?? throw new InvalidOperationException("checked");

    /// <inheritdoc cref="IManifest.Items"/>
    public virtual T[] Items() => [value];

    /// <inheritdoc cref="IManifest.Rows"/>
    public virtual T[][] Rows() => [[value]];

    /// <inheritdoc cref="IManifest.Tags"/>
    public virtual T[] Tags => [value];

    /// <inheritdoc cref="IManifest.Labels"/>
    public virtual T[] Labels { get; set; } = [value];
}

/// <summary>Its values are never null.</summary>
public class FullFeed() : Feed<string>("full");

/// <summary>Its values may be null.</summary>
public class GappedFeed() : Feed<string?>(null);

/// <summary>Has numbers.</summary>
public class NumberFeed() : Feed<int>(7);

/// <summary>Has numbers that may be missing.</summary>
public class GappedNumberFeed() : Feed<int?>(null);

/// <summary>Passes on the second of its type parameters.</summary>
public class RelayFeed<TSource, T>(T value) : Feed<T>(value);

/// <summary>Only the source may be null.</summary>
public class FullRelayFeed() : RelayFeed<string?, string>("relayed");

/// <summary>The values may be null, but not the source.</summary>
public class GappedRelayFeed() : RelayFeed<string, string?>(null);

/// <summary>Says itself that its values may be null.</summary>
public class LooseFeed<T>() : Feed<T?>(default);

/// <summary>Its values may be null, although its type argument is not.</summary>
public class LooseTextFeed : LooseFeed<string>;

/// <summary>Has arrays as its values.</summary>
public class BatchFeed<T>(T value) : Feed<T[]>([value]);

/// <summary>Has arrays without nulls.</summary>
public class FullBatchFeed() : BatchFeed<string>("batch");

/// <summary>Has arrays that may hold nulls.</summary>
public class GappedBatchFeed() : BatchFeed<string?>(null);

/// <summary>Holds a class that is generic only because of this one.</summary>
public class FeedGroup<T>
{
    /// <summary>Passes on the type parameter of the class around it.</summary>
    public class Member() : Feed<T>(default!);
}

/// <summary>Its values may be null.</summary>
public class GappedMemberFeed : FeedGroup<string?>.Member;

/// <summary>Hides arrays without nulls with others, which may hold them because of the type argument.</summary>
public class HidingFeed<T>(T value) : FullManifest
{
    /// <inheritdoc cref="IManifest.Items"/>
    public new virtual T[] Items() => [value];
}

/// <summary>Hides them with arrays without nulls.</summary>
public class FullHidingFeed() : HidingFeed<string>("hiding");

/// <summary>Hides them with arrays that may hold nulls.</summary>
public class GappedHidingFeed() : HidingFeed<string?>(null);

/// <summary>Overrides values that may be null with others that are not.</summary>
public class FilledFeed : GappedFeed
{
    /// <inheritdoc/>
    public override string First() => "filled";

    /// <inheritdoc/>
    public override string Last => "filled last";
}

#nullable disable warnings
/// <summary>C# only warns that its values may be null.</summary>
public class ListedFeed : GappedFeed, IFeed;
#nullable restore warnings

#nullable disable
/// <summary>Says nothing about null in its type argument.</summary>
public class UnmarkedFeed() : Feed<string>("unmarked");

/// <summary>Is generic and says nothing about null.</summary>
public class UnmarkedSource<T>(T value)
{
    /// <inheritdoc cref="IFeed.First"/>
    public virtual T First() => value;

    /// <inheritdoc cref="IFeed.Last"/>
    public virtual T Last => value;
}
#nullable restore

/// <summary>Only the type argument says something about null, which is that there is none.</summary>
public class FullSource() : UnmarkedSource<string>("source");

/// <summary>Only the type argument says something about null, which is that its values may be.</summary>
public class GappedSource() : UnmarkedSource<string?>(null);
