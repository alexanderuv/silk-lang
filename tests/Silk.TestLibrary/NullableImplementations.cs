using System.Diagnostics.CodeAnalysis;

namespace System;

/// <summary>Implements the interface explicitly with members that may be null.</summary>
public class SecretSilence : IUnmarkedPlayer
{
    string? IUnmarkedPlayer.Track => null;

    string? IUnmarkedPlayer.Play() => null;
}

/// <summary>Has members of its own that are never null beside the explicit ones, one of which only an attribute says may be null.</summary>
public class CoveredSilence : IUnmarkedPlayer
{
    /// <inheritdoc cref="IUnmarkedPlayer.Track"/>
    public virtual string Track => "CoveredSilence.Track";

    string? IUnmarkedPlayer.Track => null;

    /// <inheritdoc cref="IUnmarkedPlayer.Play"/>
    public virtual string Play() => "CoveredSilence.Play";

    [return: MaybeNull]
    string IUnmarkedPlayer.Play() => null;
}

/// <summary>Implements the interface with public members that may be null.</summary>
public class OpenSilence : IUnmarkedPlayer
{
    /// <inheritdoc/>
    public virtual string? Track => null;

    /// <inheritdoc/>
    public virtual string? Play() => null;
}

/// <summary>Hides the members that implement the interface with others that are never null.</summary>
public class DubbedSilence : OpenSilence
{
    /// <inheritdoc cref="IUnmarkedPlayer.Track"/>
    public new virtual string Track => "DubbedSilence.Track";

    /// <inheritdoc cref="IUnmarkedPlayer.Play"/>
    public new virtual string Play() => "DubbedSilence.Play";
}

/// <summary>Implements the interface explicitly with members that are never null, beside others that may be.</summary>
public class SecretSound : IUnmarkedPlayer
{
    /// <inheritdoc cref="IUnmarkedPlayer.Track"/>
    public virtual string? Track => null;

    string IUnmarkedPlayer.Track => "SecretSound.Track";

    /// <inheritdoc cref="IUnmarkedPlayer.Play"/>
    public virtual string? Play() => null;

    string IUnmarkedPlayer.Play() => "SecretSound.Play";
}

/// <summary>An interface whose members may be null.</summary>
public interface IQuietRadio
{
    /// <summary>Gets what is played.</summary>
    string? Track { get; }

    /// <summary>Plays.</summary>
    string? Play();
}

/// <summary>Is never null where the interface may be.</summary>
public class SecretQuietSound : IQuietRadio
{
    string IQuietRadio.Track => "SecretQuietSound.Track";

    string IQuietRadio.Play() => "SecretQuietSound.Play";
}

/// <summary>Implements the interface with public members that are never null, one of them with a setter.</summary>
public class OpenQuietSound : IQuietRadio
{
    /// <inheritdoc/>
    public virtual string Track { get; set; } = "OpenQuietSound.Track";

    /// <inheritdoc/>
    public virtual string Play() => "OpenQuietSound.Play";
}

#nullable disable
/// <summary>Says nothing about null in explicit implementations.</summary>
public class UnmarkedSecret : IUnmarkedPlayer, IQuietRadio
{
    string IUnmarkedPlayer.Track => "UnmarkedSecret.Track";

    string IUnmarkedPlayer.Play() => "UnmarkedSecret.Play";

    string IQuietRadio.Track => null;

    string IQuietRadio.Play() => null;
}
#nullable restore

/// <summary>Implements the method with one that only calls another, which may return null.</summary>
public class RelayedSound : IUnmarkedPlayer
{
    string? IUnmarkedPlayer.Play() => PlayPart();

    /// <summary>Plays a part.</summary>
    protected virtual string? PlayPart() => "RelayedSound.PlayPart";
}

/// <summary>Never returns null from what the implementation calls.</summary>
public class RelayedPart : RelayedSound
{
    /// <inheritdoc/>
    protected override string PlayPart() => "RelayedPart.PlayPart";
}

/// <summary>Declares a method that never returns null, and one of any type.</summary>
public interface ISong
{
    /// <summary>Sings.</summary>
    string Sing();

    /// <summary>Reads the score.</summary>
    object Read();
}

/// <summary>Implements the methods with protected ones, which call public ones.</summary>
public class ChoirSong : ISong
{
    string ISong.Sing() => SingPart()!;

    object ISong.Read() => ReadPart();

    /// <inheritdoc cref="ISong.Sing"/>
    public virtual string? Sing() => "ChoirSong.Sing";

    /// <inheritdoc/>
    public virtual object Read() => "ChoirSong.Read";

    /// <summary>Sings a part.</summary>
    protected virtual string? SingPart() => Sing();

    /// <summary>Reads a part.</summary>
    protected virtual object ReadPart() => Read();
}

/// <summary>Calls the protected methods of its base class, and none that overrides them.</summary>
public class LoyalSong : ChoirSong, ISong
{
    string ISong.Sing() => base.SingPart()!;

    object ISong.Read() => base.ReadPart();
}

/// <summary>Calls the public methods no more.</summary>
public class SoloSong : ChoirSong
{
    /// <inheritdoc/>
    protected override string? SingPart() => "SoloSong.SingPart";

    /// <inheritdoc/>
    protected override object ReadPart() => "SoloSong.ReadPart";
}

/// <summary>Implements a method with two that call each other and never end.</summary>
public class EndlessSong : ChoirSong
{
    /// <inheritdoc/>
    protected override object ReadPart() => Repeat();

    /// <summary>Reads a part again.</summary>
    protected virtual object Repeat() => ReadPart();
}

/// <summary>Never returns null from the property that the added method of <see cref="Failure"/> would call, and says so.</summary>
public class ExplainedFailure : Exception, IUnmarkedFailure
{
    /// <summary>Creates a failure with a cause.</summary>
    public ExplainedFailure() : base("failure", new InvalidOperationException("cause")) { }

    Exception IUnmarkedFailure.InnerException => InnerException!;
}

/// <summary>Has a method that may return null.</summary>
public class Humming
{
    /// <inheritdoc cref="IUnmarkedPlayer.Play"/>
    public string? Play() => "Humming.Play";
}

/// <summary>Implements the method with one of a base class that may return null, but says that it does not.</summary>
public class SureHumming : Humming, IUnmarkedPlayer
{
    string IUnmarkedPlayer.Play() => Play()!;
}

/// <summary>Implements the method with one that only calls another, which only this assembly can override.</summary>
public class InternalRelay : IUnmarkedPlayer
{
    string? IUnmarkedPlayer.Play() => PlayPart();

    internal virtual string? PlayPart() => null;
}

/// <summary>Never returns null from what the implementation calls.</summary>
public class SureInternalRelay : InternalRelay
{
    internal override string PlayPart() => "SureInternalRelay.PlayPart";
}

/// <summary>Implements the methods of two interfaces with one that says nothing about null.</summary>
public class UnmarkedRelay : IUnmarkedPlayer, IQuietRadio
{
    string? IQuietRadio.Track => null;

    string? IUnmarkedPlayer.Play() => PlayPart();

    string? IQuietRadio.Play() => PlayPart();

#nullable disable
    /// <summary>Plays a part.</summary>
    protected virtual string PlayPart() => "UnmarkedRelay.PlayPart";
#nullable restore
}

/// <summary>Leaves the property to the default of the interface.</summary>
public class TracklessPlayer : IUnmarkedPlayer
{
    /// <inheritdoc/>
    public virtual string Play() => "TracklessPlayer.Play";
}

/// <summary>Has a property that may be null, which does not implement that of the interface.</summary>
public class LostTrackPlayer : TracklessPlayer
{
    /// <summary>Gets nothing.</summary>
    public virtual string? Track => null;
}

#nullable disable
/// <summary>An interface that says nothing about null, with a member like one of <see cref="Exception"/>.</summary>
public interface IUnmarkedFailure
{
    /// <summary>Gets what caused the failure.</summary>
    Exception InnerException { get; }
}
#nullable restore

/// <summary>
/// Implements the interface with a property of another assembly that may be null and is not virtual. The C# compiler adds a method
/// that calls it.
/// </summary>
public class Failure : Exception, IUnmarkedFailure;

/// <summary>Has a method whose value may be null.</summary>
public class PartOf<T>
{
    /// <summary>Gets a part.</summary>
    public virtual T? Part() => default;
}

/// <summary>Implements the method with one that only calls that of a generic class.</summary>
public class PartPlayer : PartOf<string>, IUnmarkedPlayer
{
    string? IUnmarkedPlayer.Play() => Part();
}

#nullable disable warnings
/// <summary>C# only warns that the array of the explicit implementation may hold nulls.</summary>
public class SecretItemList : IItemList
{
    string?[] IItemList.Items() => [null];
}
#nullable restore warnings

/// <summary>Hides the array that implements the interface, and may hold nulls, with one that holds none.</summary>
public class DubbedItemList : ItemList
{
    /// <inheritdoc cref="IItemList.Items"/>
    public new virtual string[] Items() => ["DubbedItemList.Items"];
}

/// <summary>Implements the interface explicitly with an array without nulls.</summary>
public class SureItemList : IItemList
{
    string[] IItemList.Items() => ["SureItemList.Items"];
}

#nullable disable warnings
/// <summary>Calls values of its generic base class, which may be null because of the type argument.</summary>
public class GappedFeedPlayer : GappedFeed, IUnmarkedPlayer, IItemList
{
    string? IUnmarkedPlayer.Play() => First();

    string?[] IItemList.Items() => Items();
}

/// <summary>Calls values that are never null because of the type argument.</summary>
public class FullFeedPlayer : FullFeed, IUnmarkedPlayer, IItemList
{
    string? IUnmarkedPlayer.Play() => First();

    string?[] IItemList.Items() => Items();
}
#nullable restore warnings

#nullable disable
/// <summary>Says nothing about null, and has members like those of <see cref="Feed{T}"/>.</summary>
public interface IUnmarkedFeed
{
    /// <summary>Gets the first value.</summary>
    string First();
}
#nullable restore

#nullable disable warnings
/// <summary>Implements the interfaces with values that may be null because of the type argument.</summary>
public class GappedFeedList : GappedFeed, IUnmarkedFeed, IItemList;
#nullable restore warnings

/// <summary>Hides them with others that are never null.</summary>
public class DubbedGappedFeedList : GappedFeedList
{
    /// <inheritdoc cref="IUnmarkedFeed.First"/>
    public new virtual string First() => "DubbedGappedFeedList.First";

    /// <inheritdoc cref="IItemList.Items"/>
    public new virtual string[] Items() => ["DubbedGappedFeedList.Items"];
}

/// <summary>Implements the interfaces with values that are never null because of the type argument.</summary>
public class FullFeedList : FullFeed, IUnmarkedFeed, IItemList;

/// <summary>Hides them with others that may be null.</summary>
public class DubbedFullFeedList : FullFeedList
{
    /// <inheritdoc cref="IUnmarkedFeed.First"/>
    public new virtual string? First() => null;

    /// <inheritdoc cref="IItemList.Items"/>
    public new virtual string?[] Items() => [null];
}

/// <summary>A generic interface with a value.</summary>
public interface ISourceOf<T>
{
    /// <summary>Gets the value.</summary>
    T Next();
}

/// <summary>Calls the member of a generic interface, which may return null because of the type argument.</summary>
public class SourcePlayer : IUnmarkedPlayer, IQuietRadio, ISourceOf<string?>
{
    string? IQuietRadio.Track => null;

    string? IUnmarkedPlayer.Play() => ((ISourceOf<string?>)this).Next();

    string? IQuietRadio.Play() => ((ISourceOf<string?>)this).Next();

    string? ISourceOf<string?>.Next() => null;
}
