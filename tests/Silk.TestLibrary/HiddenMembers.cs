namespace System;

/// <summary>An interface that no class here has.</summary>
public interface IPlayer
{
    /// <summary>Gets or sets the title.</summary>
    string Title { get; set; }

    /// <summary>Plays.</summary>
    string Play();
}

/// <summary>An interface with a property that is only read.</summary>
public interface ITitled
{
    /// <summary>Gets the title.</summary>
    string Title { get; }
}

/// <summary>An interface with members of a general type.</summary>
public interface ILoader
{
    /// <summary>Gets the origin.</summary>
    object Origin { get; }

    /// <summary>Loads something.</summary>
    object Load();
}

/// <summary>An interface with a default member.</summary>
public interface IDefaultPlayer
{
    /// <summary>Plays.</summary>
    string Play() => "IDefaultPlayer.Play";
}

/// <summary>An interface with a parameter.</summary>
public interface IEcho
{
    /// <summary>Repeats a number.</summary>
    string Echo(int value);
}

/// <summary>An interface with an event.</summary>
public interface IEnding
{
    /// <summary>Is raised at the end.</summary>
    event Action? Ended;
}

/// <summary>An interface with an indexer.</summary>
public interface ITracks
{
    /// <summary>Gets or sets a track.</summary>
    string this[int index] { get; set; }
}

/// <summary>An interface with default members that Silk cannot declare.</summary>
public interface IDefaultExtras
{
    /// <summary>Is raised at the end.</summary>
    event Action? Ended { add { } remove { } }

    /// <summary>Gets a track.</summary>
    string this[int index] => "default";

    /// <summary>Copies to a medium.</summary>
    string Copy<T>() => "default";
}

/// <summary>An interface with a generic method.</summary>
public interface ICopier
{
    /// <summary>Copies to a medium.</summary>
    string Copy<T>();
}

/// <summary>An interface with a <c>ref</c> parameter.</summary>
public interface ISeeker
{
    /// <summary>Moves to another position.</summary>
    string Seek(ref int position);
}

/// <summary>An interface with a method that returns a reference.</summary>
public interface ICounted
{
    /// <summary>Gets the count itself.</summary>
    ref int Count();
}

/// <summary>An interface with a default member that only interfaces and implementations can call.</summary>
public interface IHiddenPlayer
{
    /// <summary>Plays.</summary>
    protected string Play() => "IHiddenPlayer.Play";
}

/// <summary>Gives an indexer another body.</summary>
public interface IFirstExtras : IDefaultExtras
{
    string IDefaultExtras.this[int index] => "first";
}

/// <summary>Gives the same indexer yet another body.</summary>
public interface ISecondExtras : IDefaultExtras
{
    string IDefaultExtras.this[int index] => "second";
}

/// <summary>An interface with a property that has a body for the getter and the setter.</summary>
public interface IDefaultTitle
{
    /// <summary>Gets or sets the title.</summary>
    string Title { get => "IDefaultTitle.Title"; set { } }
}

/// <summary>An interface with a default member that has a <c>ref</c> parameter.</summary>
public interface IDefaultSeeker
{
    /// <summary>Moves to another position.</summary>
    string Seek(ref int position) => "IDefaultSeeker.Seek";
}

/// <summary>Uses the interfaces that Silk cannot implement.</summary>
public static class Decks
{
    /// <summary>Calls the method.</summary>
    public static string Seek(ISeeker seeker)
    {
        var position = 1;
        return seeker.Seek(ref position);
    }

    /// <summary>Calls the method.</summary>
    public static int Count(ICounted counted) => counted.Count();
}

/// <summary>A class whose virtual members have the signatures of those of the interfaces, and are hidden.</summary>
public class Tape
{
    /// <summary>Is raised at the end.</summary>
    public virtual event Action? Ended;

    /// <summary>Gets or sets the title.</summary>
    public virtual string Title { get; set; } = "Tape.Title";

    /// <summary>Gets the origin.</summary>
    public virtual object Origin => "Tape.Origin";

    /// <summary>Gets or sets a track.</summary>
    public virtual string this[int index] { get => $"Tape {index}"; set => Ended?.Invoke(); }

    /// <summary>Plays.</summary>
    public virtual string Play() => "Tape.Play";

    /// <summary>Loads something.</summary>
    public virtual object Load() => "Tape.Load";
}

/// <summary>Hides members with others that are not virtual.</summary>
public class CleanTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    public new string Title { get; set; } = "CleanTape.Title";

    /// <inheritdoc cref="Tape.Origin"/>
    public new string Origin => "CleanTape.Origin";

    /// <inheritdoc cref="Tape.Play"/>
    public new string Play() => "CleanTape.Play";

    /// <inheritdoc cref="Tape.Load"/>
    public new string Load() => "CleanTape.Load";
}

/// <summary>Hides members with virtual ones.</summary>
public class RemixTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    public new virtual string Title { get; set; } = "RemixTape.Title";

    /// <inheritdoc cref="Tape.Origin"/>
    public new virtual string Origin => "RemixTape.Origin";

    /// <inheritdoc cref="Tape.Play"/>
    public new virtual string Play() => "RemixTape.Play";

    /// <inheritdoc cref="Tape.Load"/>
    public new virtual string Load() => "RemixTape.Load";
}

/// <summary>Hides members with virtual ones whose types are not reference types.</summary>
public class NumberedRemix : Tape
{
    /// <inheritdoc cref="Tape.Origin"/>
    public new virtual int Origin => 0;

    /// <inheritdoc cref="Tape.Load"/>
    public new virtual int Load() => 0;
}

/// <summary>Overrides the members that hide others, of <c>Title</c> only the getter.</summary>
public class LiveTape : RemixTape
{
    /// <inheritdoc/>
    public override string Title => $"LiveTape {base.Title}";

    /// <inheritdoc/>
    public override string Origin => "LiveTape.Origin";

    /// <inheritdoc/>
    public override string Play() => "LiveTape.Play";

    /// <inheritdoc/>
    public override string Load() => "LiveTape.Load";
}

/// <summary>Overrides members with a more specific type, which hides nothing.</summary>
public class DubbedTape : Tape
{
    /// <inheritdoc/>
    public override string Origin => "DubbedTape.Origin";

    /// <inheritdoc/>
    public override string Load() => "DubbedTape.Load";
}

/// <summary>Hides a property with one that has a setter and a more specific type.</summary>
public class RelabelledTape : Tape
{
    /// <inheritdoc cref="Tape.Origin"/>
    public new virtual string Origin { get; set; } = "RelabelledTape.Origin";
}

/// <summary>Implements a property explicitly, beside one with a setter and a more specific type.</summary>
public class EditableOrigin : IOrigin
{
    /// <summary>Gets or sets the value as text.</summary>
    public string Value { get; set; } = "EditableOrigin.Value";

    object IOrigin.Value => 42;
}

/// <summary>Hides members with others of the same types, where the hidden ones have a more specific type than the interface.</summary>
public class RedubbedTape : DubbedTape
{
    /// <inheritdoc cref="Tape.Origin"/>
    public new virtual string Origin => "RedubbedTape.Origin";

    /// <inheritdoc cref="Tape.Load"/>
    public new string Load() => "RedubbedTape.Load";
}

/// <summary>Does so with a property that has a setter.</summary>
public class RelabelledDub : DubbedTape
{
    /// <inheritdoc cref="Tape.Origin"/>
    public new virtual string Origin { get; set; } = "RelabelledDub.Origin";
}

/// <summary>Hides members with virtual ones of another type that is more specific.</summary>
public class SortableTape : Tape
{
    /// <inheritdoc cref="Tape.Origin"/>
    public new virtual IComparable Origin => 1;

    /// <inheritdoc cref="Tape.Load"/>
    public new virtual IComparable Load() => 2;
}

/// <summary>Hides a method with one that returns a type parameter.</summary>
public class MixedTape<T> : Tape
{
    /// <inheritdoc cref="Tape.Load"/>
    public new virtual T Load() => default!;
}

/// <summary>Has such a method that returns text.</summary>
public class TextTape : MixedTape<string>;

/// <summary>Implements an interface.</summary>
public class Loader : ILoader
{
    /// <inheritdoc/>
    public virtual object Origin => 42;

    /// <inheritdoc/>
    public virtual object Load() => 43;
}

/// <summary>Hides what implements the interface.</summary>
public class NewLoader : Loader
{
    /// <inheritdoc cref="Loader.Origin"/>
    public new string Origin => "NewLoader.Origin";

    /// <inheritdoc cref="Loader.Load"/>
    public new virtual string Load() => "NewLoader.Load";
}

/// <summary>Does so in an abstract class.</summary>
public abstract class AbstractLoader : Loader
{
    /// <inheritdoc cref="Loader.Origin"/>
    public new virtual string Origin => "AbstractLoader.Origin";

    /// <inheritdoc cref="Loader.Load"/>
    public new string Load() => "AbstractLoader.Load";
}

/// <summary>Hides the property with one that has a setter, and overrides the method with a more specific type.</summary>
public class SettableLoader : Loader
{
    /// <inheritdoc cref="Loader.Origin"/>
    public new string Origin { get; set; } = "SettableLoader.Origin";

    /// <inheritdoc/>
    public override string Load() => "SettableLoader.Load";
}

/// <summary>Implements an interface explicitly, beside public members of its names.</summary>
public class SeparateLoader : ILoader
{
    /// <summary>Gets the origin as text.</summary>
    public string Origin => "SeparateLoader.Origin";

    object ILoader.Origin => 42;

    /// <summary>Loads some text.</summary>
    public string Load() => "SeparateLoader.Load";

    object ILoader.Load() => 43;
}

/// <summary>Implements an interface explicitly, without public members of its names.</summary>
public class ExplicitLoader : ILoader
{
    object ILoader.Origin => 42;

    object ILoader.Load() => 43;
}

/// <summary>Implements an interface explicitly with the public members of its names.</summary>
public class ForwardingLoader : ILoader
{
    /// <summary>Gets the origin as text.</summary>
    public string Origin => "ForwardingLoader.Origin";

    object ILoader.Origin => Origin;

    /// <summary>Loads some text.</summary>
    public string Load() => "ForwardingLoader.Load";

    object ILoader.Load() => Load();
}

/// <summary>Hides members that the interface runs and that have a more specific type.</summary>
public class HiddenForwardingLoader : ForwardingLoader
{
    /// <inheritdoc cref="ForwardingLoader.Origin"/>
    public new string Origin => "HiddenForwardingLoader.Origin";

    /// <inheritdoc cref="ForwardingLoader.Load"/>
    public new string Load() => "HiddenForwardingLoader.Load";
}

/// <summary>Hides members with others that only subclasses can use.</summary>
public class SecretTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    protected new string Title { get; set; } = "SecretTape.Title";

    /// <inheritdoc cref="Tape.Play"/>
    protected new virtual string Play() => "SecretTape.Play";
}

/// <summary>Hides members with virtual ones that only subclasses can use.</summary>
public class HushedTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    protected new virtual string Title { get; set; } = "HushedTape.Title";

    /// <inheritdoc cref="Tape.Play"/>
    protected new virtual string Play() => "HushedTape.Play";
}

/// <summary>Overrides the members that only subclasses can use.</summary>
public class MuffledTape : HushedTape
{
    /// <inheritdoc/>
    protected override string Title => "MuffledTape.Title";

    /// <inheritdoc/>
    protected override string Play() => "MuffledTape.Play";
}

/// <summary>Hides members with others that only this assembly can use.</summary>
public class InternalTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    internal new virtual string Title { get; set; } = "InternalTape.Title";

    /// <inheritdoc cref="Tape.Play"/>
    internal new string Play() => "InternalTape.Play";
}

/// <summary>Hides members with static ones.</summary>
public class SharedTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    public static new string Title { get; set; } = "SharedTape.Title";

    /// <inheritdoc cref="Tape.Play"/>
    public static new string Play() => "SharedTape.Play";
}

/// <summary>Hides members with others whose types do not fit the interfaces.</summary>
public class CountedTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    public new int Title { get; set; } = 1;

    /// <inheritdoc cref="Tape.Origin"/>
    public new int Origin => 2;

    /// <inheritdoc cref="Tape.Play"/>
    public new int Play() => 3;

    /// <inheritdoc cref="Tape.Load"/>
    public new int Load() => 4;
}

/// <summary>Hides a property with one that only has a getter, and an indexer in the same way.</summary>
public class ReadOnlyTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    public new string Title => "ReadOnlyTape.Title";

    /// <inheritdoc cref="Tape.this"/>
    public new virtual string this[int index] => $"ReadOnlyTape {index}";
}

/// <summary>Hides a property with a virtual one that only has a getter, and an event.</summary>
public class SealedTape : Tape
{
    /// <inheritdoc cref="Tape.Ended"/>
    public new event Action? Ended;

    /// <inheritdoc cref="Tape.Title"/>
    public new virtual string Title => "SealedTape.Title";

    /// <summary>Raises the event.</summary>
    public void End() => Ended?.Invoke();
}

/// <summary>Hides a property with one that only has a setter.</summary>
public class BlankTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    public new string Title { set => Console.WriteLine($"BlankTape got {value}"); }
}

/// <summary>Hides a property with one that only subclasses can assign.</summary>
public class MasterTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    public new virtual string Title { get; protected set; } = "MasterTape.Title";
}

/// <summary>Hides a property with one that only subclasses can read.</summary>
public class LockedTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    public new string Title { protected get; set; } = "LockedTape.Title";
}

/// <summary>Hides a property with one that can be assigned only while the object is created.</summary>
public class PressedTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    public new virtual string Title { get; init; } = "PressedTape.Title";
}

/// <summary>Has a property that can be assigned only while the object is created, and that hides nothing.</summary>
public class EngravedTape
{
    /// <summary>Gets the title.</summary>
    public virtual string Title { get; init; } = "EngravedTape.Title";

    /// <summary>Plays.</summary>
    public virtual string Play() => "EngravedTape.Play";
}

/// <summary>A generic class with members that are hidden.</summary>
/// <typeparam name="T">The type of a value.</typeparam>
public class Loop<T>
{
    /// <summary>Gets or sets the title.</summary>
    public virtual string Title { get; set; } = "Loop.Title";

    /// <summary>Plays.</summary>
    public virtual string Play() => "Loop.Play";

    /// <summary>Repeats a value.</summary>
    public virtual string Echo(T value) => $"Loop.Echo {value}";
}

/// <summary>Hides the members of a generic class.</summary>
public class ShortLoop : Loop<int>
{
    /// <inheritdoc cref="Loop{T}.Title"/>
    public new string Title { get; set; } = "ShortLoop.Title";

    /// <inheritdoc cref="Loop{T}.Play"/>
    public new string Play() => "ShortLoop.Play";

    /// <inheritdoc cref="Loop{T}.Echo"/>
    public new string Echo(int value) => $"ShortLoop.Echo {value}";
}

/// <summary>A generic class that hides members.</summary>
/// <typeparam name="T">Not used.</typeparam>
public class Bootleg<T> : Tape
{
    /// <inheritdoc cref="Tape.Play"/>
    public new string Play() => "Bootleg.Play";

    /// <inheritdoc cref="Tape.Load"/>
    public new string Load() => "Bootleg.Load";
}

/// <summary>Inherits members that hide others from a generic class.</summary>
public class RareTape : Bootleg<int>;

/// <summary>Has an interface, and implements it with members that a subclass hides.</summary>
public class Album : IPlayer
{
    /// <inheritdoc/>
    public virtual string Title { get; set; } = "Album.Title";

    /// <inheritdoc/>
    public virtual string Play() => "Album.Play";
}

/// <summary>Hides the members that implement the interface.</summary>
public class Reissue : Album
{
    /// <inheritdoc cref="Album.Title"/>
    public new string Title { get; set; } = "Reissue.Title";

    /// <inheritdoc cref="Album.Play"/>
    public new string Play() => "Reissue.Play";
}

/// <summary>Hides members again, with others that leave the interfaces to those of <see cref="CleanTape"/>.</summary>
public class BoxedTape : CleanTape
{
    /// <inheritdoc cref="Tape.Title"/>
    public new int Title { get; set; } = 1;

    /// <inheritdoc cref="Tape.Origin"/>
    protected new string Origin => "BoxedTape.Origin";

    /// <inheritdoc cref="Tape.Play"/>
    public static new string Play() => "BoxedTape.Play";

    /// <inheritdoc cref="Tape.Load"/>
    public new int Load() => 1;
}

/// <summary>Has members that are not virtual and are hidden.</summary>
public class Vinyl
{
    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; } = "Vinyl.Title";

    /// <summary>Plays.</summary>
    public string Play() => "Vinyl.Play";
}

/// <summary>Hides members with those of another kind, or that only subclasses can use.</summary>
public class SleevedVinyl : Vinyl
{
    /// <summary>Hides the property.</summary>
    public new string Title = "SleevedVinyl.Title";

    /// <inheritdoc cref="Vinyl.Play"/>
    protected new string Play() => "SleevedVinyl.Play";
}

/// <summary>Hides members with others that may be null.</summary>
public class WornTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    public new string? Title { get; set; }

    /// <inheritdoc cref="Tape.Play"/>
    public new string? Play() => null;
}

/// <summary>Has virtual members that may be null, in a class that has no interface.</summary>
public class SilentTape
{
    /// <inheritdoc cref="IPlayer.Title"/>
    public virtual string? Title { get; set; }

    /// <inheritdoc cref="IPlayer.Play"/>
    public virtual string? Play() => null;
}

/// <summary>Says that members which may be null are not.</summary>
public class LabelledTape : SilentTape
{
    /// <inheritdoc/>
    [Diagnostics.CodeAnalysis.AllowNull]
    public override string Title { get => base.Title ?? "LabelledTape.Title"; set => base.Title = value; }

    /// <inheritdoc/>
    public override string Play() => "LabelledTape.Play";
}

#nullable disable
/// <summary>An interface that says nothing about null.</summary>
public interface IUnmarkedPlayer
{
    /// <summary>Gets what is played.</summary>
    string Track => "IUnmarkedPlayer.Track";

    /// <summary>Plays.</summary>
    string Play();
}

/// <summary>Implements the interface, and says nothing about null either.</summary>
public class UnmarkedRadio : IUnmarkedPlayer
{
    /// <inheritdoc/>
    public virtual string Track => "UnmarkedRadio.Track";

    /// <inheritdoc/>
    public virtual string Play() => "UnmarkedRadio.Play";
}
#nullable restore

/// <summary>Overrides a method that says nothing about null with one that may return it.</summary>
public class SilentRadio : UnmarkedRadio
{
    /// <inheritdoc/>
    public override string? Play() => null;
}

/// <summary>Implements the interface, and is never null.</summary>
public class SureRadio : IUnmarkedPlayer
{
    /// <inheritdoc/>
    public virtual string Track => "SureRadio.Track";

    /// <inheritdoc/>
    public virtual string Play() => "SureRadio.Play";
}

/// <summary>Hides the members that implement the interface with others that may be null.</summary>
public class HiddenRadio : SureRadio
{
    /// <inheritdoc cref="SureRadio.Track"/>
    public new virtual string? Track => null;

    /// <inheritdoc cref="SureRadio.Play"/>
    public new virtual string? Play() => null;
}

/// <summary>An interface with a property that is only assigned.</summary>
public interface IRetitled
{
    /// <summary>Sets the title.</summary>
    string Title { set; }
}

/// <summary>An interface with members that may be null.</summary>
public interface IQuietPlayer
{
    /// <inheritdoc cref="IPlayer.Title"/>
    string? Title { get; set; }

    /// <inheritdoc cref="IPlayer.Play"/>
    string? Play();
}

/// <summary>Has a method that may return null, which implements one that says nothing about it.</summary>
public class UnmarkedPlayer : SilentTape, IUnmarkedPlayer;

/// <summary>An interface with an indexer that has a body and is not null.</summary>
public interface IIndexedTape
{
    /// <summary>Gets a part.</summary>
    string this[int index] => $"IIndexedTape {index}";
}

/// <summary>Has an indexer that may be null.</summary>
public class GappedTape
{
    /// <summary>Gets a part.</summary>
    public virtual string? this[int index] => null;
}

/// <summary>Implements an interface with a method that does not return null, beside its own that may.</summary>
public class SilentPlayer : SilentTape, IPlayer
{
    /// <inheritdoc cref="IPlayer.Title"/>
    public new string Title { get; set; } = "SilentPlayer.Title";

    string IPlayer.Play() => "SilentPlayer.Play";
}

/// <summary>Has virtual members that Silk cannot declare.</summary>
public class Deck
{
    /// <summary>The count.</summary>
    protected int Total = 5;

    /// <summary>Copies to a medium.</summary>
    public virtual string Copy<T>() => "Deck.Copy";

    /// <summary>Moves to another position.</summary>
    public virtual string Seek(ref int position) => "Deck.Seek";

    /// <summary>Gets the count itself.</summary>
    public virtual ref int Count() => ref Total;
}

/// <summary>Hides a generic method, and one with a method that returns another kind of reference.</summary>
public class DoubleDeck : Deck
{
    /// <inheritdoc cref="Deck.Copy"/>
    public new string Copy<T>() => "DoubleDeck.Copy";

    /// <summary>Is an overload, which C# tells from the other by <c>out</c>.</summary>
    public string Seek(out int position)
    {
        position = 2;
        return "DoubleDeck.Seek";
    }

    /// <inheritdoc cref="Deck.Count"/>
    public new ref readonly int Count() => ref Total;
}

/// <summary>Returns a reference that cannot be assigned, and hides nothing.</summary>
public class LockedDeck
{
    private readonly int _count = 6;

    /// <summary>Gets the count itself.</summary>
    public virtual ref readonly int Count() => ref _count;
}

/// <summary>A generic class that hides a method with one whose type is the type parameter.</summary>
/// <typeparam name="T">The type of what is played.</typeparam>
public class Sampler<T> : Tape
{
    /// <inheritdoc cref="Tape.Play"/>
    public new T? Play() => default;
}

/// <summary>Inherits a method that does not have the type of the one that it hides.</summary>
public class IntSampler : Sampler<int>;

/// <summary>Inherits a method that has the type of the one that it hides.</summary>
public class StringSampler : Sampler<string>;

/// <summary>A generic class that hides members with others whose types are the type parameter.</summary>
/// <typeparam name="T">The type of what is loaded.</typeparam>
public class Loader<T> : Tape
{
    /// <inheritdoc cref="Tape.Load"/>
    public new T? Load() => default;
}

/// <summary>Has a method with a more specific type than the one that it hides.</summary>
public class StringLoader : Loader<string>;

/// <summary>Has a method with the type of the one that it hides.</summary>
public class ObjectLoader : Loader<object>;

/// <summary>A generic class that hides a method that is not virtual.</summary>
/// <typeparam name="T">The type of what is played.</typeparam>
public class Pressing<T> : Vinyl
{
    /// <inheritdoc cref="Vinyl.Play"/>
    public new T? Play() => default;
}

/// <summary>Inherits a method that does not have the type of the one that it hides.</summary>
public class IntPressing : Pressing<int>;

/// <summary>Has only members with more specific types than those of the interface.</summary>
public class Clip
{
    /// <inheritdoc cref="Tape.Origin"/>
    public virtual string Origin => "Clip.Origin";

    /// <inheritdoc cref="Tape.Load"/>
    public string Load() => "Clip.Load";
}

/// <summary>Hides them with others of the same types.</summary>
public class ShortClip : Clip
{
    /// <inheritdoc cref="Tape.Origin"/>
    public new string Origin => "ShortClip.Origin";

    /// <inheritdoc cref="Tape.Load"/>
    public new string Load() => "ShortClip.Load";
}

/// <summary>Has a property without a setter.</summary>
public class Sticker
{
    /// <summary>Gets the title.</summary>
    public string Title => "Sticker.Title";
}

/// <summary>Hides the property with a field.</summary>
public class TornSticker : Sticker
{
    /// <summary>Hides the property.</summary>
    public new int Title = 1;
}

/// <summary>Hides an indexer with one that is not virtual.</summary>
public class MutedTape : Tape
{
    /// <inheritdoc cref="Tape.this"/>
    public new string this[int index] => $"MutedTape {index}";
}

/// <summary>Hides a method with one of another type.</summary>
public class MuteLoop : ShortLoop
{
    /// <inheritdoc cref="Loop{T}.Echo"/>
    public new int Echo(int value) => value;
}

/// <summary>Has an indexer that is not virtual.</summary>
public class NumberedReel
{
    /// <inheritdoc cref="Tape.this"/>
    public string this[int index] => $"NumberedReel {index}";
}

/// <summary>Leaves the default members to the interface.</summary>
public class BareReel : IDefaultExtras;

/// <summary>Has a virtual indexer, which does not implement the interface of the base class.</summary>
public class LabelledReel : BareReel
{
    /// <inheritdoc cref="Tape.this"/>
    public virtual string this[int index] => $"LabelledReel {index}";
}

/// <summary>Has an event that is not virtual.</summary>
public class EndingReel
{
    /// <inheritdoc cref="Tape.Ended"/>
    public event Action? Ended { add { } remove { } }
}

/// <summary>Has a generic method that is not virtual.</summary>
public class CopiedReel
{
    /// <inheritdoc cref="Deck.Copy"/>
    public string Copy<T>() => "CopiedReel.Copy";
}

/// <summary>Has a method that is not virtual.</summary>
public class PlayedReel
{
    /// <inheritdoc cref="Tape.Play"/>
    public string Play() => "PlayedReel.Play";
}

/// <summary>Has a method with a <c>ref</c> parameter that is not virtual.</summary>
public class SoughtReel
{
    /// <inheritdoc cref="Deck.Seek"/>
    public string Seek(ref int position) => "SoughtReel.Seek";
}

/// <summary>Leaves the default member to the interface.</summary>
public class StillReel : IDefaultSeeker;

/// <summary>Has a virtual method that the runtime does not tell from the one of the interface, but C# does.</summary>
public class SkippedReel : StillReel
{
    /// <summary>Sets a position.</summary>
    public virtual string Seek(out int position)
    {
        position = 4;
        return "SkippedReel.Seek";
    }
}

/// <summary>Has members with the names of others that differ in their kind, their types or how they are called.</summary>
public class ForeignReel
{
    /// <summary>Gets a number.</summary>
    public int this[int index] => index;

    /// <summary>Is not generic.</summary>
    public string Copy() => "ForeignReel.Copy";

    /// <inheritdoc cref="Tape.Play"/>
    public static string Play() => "ForeignReel.Play";

    /// <summary>Sets a position.</summary>
    public string Seek(out int position)
    {
        position = 3;
        return "ForeignReel.Seek";
    }
}

/// <summary>Has methods with parameters that are hidden.</summary>
public class LongEcho
{
    /// <summary>Counts echoes.</summary>
    public static string Count(int value) => $"LongEcho.Count {value}";

    /// <summary>Repeats a number.</summary>
    public virtual string Echo(int value) => $"LongEcho.Echo {value}";

    /// <summary>Repeats anything, also a number that no other overload accepts.</summary>
    public virtual string Echo(object value) => $"LongEcho.Echo any {value}";

    /// <summary>Changes the volume.</summary>
    public virtual string Fade(int from, int to = 59) => $"LongEcho.Fade {from} {to}";

    /// <summary>Repeats a number quietly.</summary>
    public virtual string Hush(int value) => $"LongEcho.Hush {value}";
}

/// <summary>Hides members with virtual ones, of which one has no default value and one is for subclasses only.</summary>
public class ShortEcho : LongEcho
{
    /// <inheritdoc cref="LongEcho.Count"/>
    public new virtual string Count(int value) => $"ShortEcho.Count {value}";

    /// <inheritdoc cref="LongEcho.Echo"/>
    public new virtual string Echo(int value) => $"ShortEcho.Echo {value}";

    /// <inheritdoc cref="LongEcho.Fade"/>
    public new virtual string Fade(int from, int to) => $"ShortEcho.Fade {from} {to}";

    /// <inheritdoc cref="LongEcho.Hush"/>
    protected new virtual string Hush(int value) => $"ShortEcho.Hush {value}";
}

/// <summary>Overrides the member that only subclasses can use.</summary>
public class MuffledEcho : ShortEcho
{
    /// <inheritdoc/>
    protected override string Hush(int value) => $"MuffledEcho.Hush {value}";
}
