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

/// <summary>Hides members with others that only subclasses can use.</summary>
public class SecretTape : Tape
{
    /// <inheritdoc cref="Tape.Title"/>
    protected new string Title { get; set; } = "SecretTape.Title";

    /// <inheritdoc cref="Tape.Play"/>
    protected new virtual string Play() => "SecretTape.Play";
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
