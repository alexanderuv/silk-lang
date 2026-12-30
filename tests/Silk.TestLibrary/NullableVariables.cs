using System.Diagnostics.CodeAnalysis;

namespace System;

/// <summary>Sets a variable that is never null.</summary>
public interface ITextTry
{
    /// <summary>Sets <paramref name="x"/>.</summary>
    bool TryGet(out string x);
}

/// <summary>Sets a variable that may be null.</summary>
public interface IGappedTextTry
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    bool TryGet(out string? x);
}

/// <summary>Has a body for the member, which a class that does not fit must not replace.</summary>
public interface IDefaultTextTry
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    bool TryGet(out string x)
    {
        x = "default";
        return true;
    }
}

/// <summary>Reads and sets a variable that is never null.</summary>
public interface ITextSwap
{
    /// <summary>Changes <paramref name="x"/>.</summary>
    void Swap(ref string x);
}

/// <summary>Reads and sets a variable that may be null.</summary>
public interface IGappedTextSwap
{
    /// <inheritdoc cref="ITextSwap.Swap"/>
    void Swap(ref string? x);
}

/// <summary>Sets a variable to an array without nulls.</summary>
public interface ITextSplit
{
    /// <summary>Sets <paramref name="x"/>.</summary>
    void Split(out string[] x);
}

/// <summary>Sets a variable to an array that may hold nulls.</summary>
public interface IGappedTextSplit
{
    /// <inheritdoc cref="ITextSplit.Split"/>
    void Split(out string?[] x);
}

/// <summary>Only takes values, by value and by reference.</summary>
public interface IGappedTextTake
{
    /// <summary>Takes a text.</summary>
    string Take(string? x);

    /// <summary>Takes a reference to a text.</summary>
    string Look(in string? x);
}

/// <summary>Sets a number.</summary>
public interface INumberTry
{
    /// <summary>Sets <paramref name="x"/>.</summary>
    bool TryGet(out int x);
}

/// <summary>Sets variables that are never null.</summary>
public class FullText
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    public virtual bool TryGet(out string x)
    {
        x = "full";
        return true;
    }

    /// <inheritdoc cref="ITextSwap.Swap"/>
    public virtual void Swap(ref string x) => x = $"{x} swapped";

    /// <inheritdoc cref="ITextSplit.Split"/>
    public virtual void Split(out string[] x) => x = ["full part"];

    /// <inheritdoc cref="IGappedTextTake.Take"/>
    public virtual string Take(string x) => x ?? "null";

    /// <inheritdoc cref="IGappedTextTake.Look"/>
    public virtual string Look(in string x) => x ?? "null";
}

/// <summary>Sets variables that may be null.</summary>
public class GappedText
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    public virtual bool TryGet(out string? x)
    {
        x = null;
        return true;
    }

    /// <inheritdoc cref="ITextSwap.Swap"/>
    public virtual void Swap(ref string? x) => x = null;

    /// <inheritdoc cref="ITextSplit.Split"/>
    public virtual void Split(out string?[] x) => x = [null];
}

/// <summary>Only an attribute says that the variable may be null.</summary>
public class MaybeText
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    public virtual bool TryGet([MaybeNull] out string x)
    {
        x = null;
        return true;
    }

    /// <inheritdoc cref="ITextSwap.Swap"/>
    public virtual void Swap([MaybeNull] ref string x) => x = null;
}

/// <summary>An attribute says that the variable may be null for one result.</summary>
public class MaybeWhenText
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    public virtual bool TryGet([MaybeNullWhen(false)] out string x)
    {
        x = null;
        return false;
    }
}

/// <summary>An attribute says that the variable is never null after a call.</summary>
public class SureText
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    public virtual bool TryGet([NotNull] out string? x)
    {
        x = "sure";
        return true;
    }

    /// <inheritdoc cref="ITextSwap.Swap"/>
    public virtual void Swap([NotNull] ref string? x) => x ??= "sure";
}

/// <summary>An attribute says that the variable may be null before a call.</summary>
public class AllowingText
{
    /// <inheritdoc cref="ITextSwap.Swap"/>
    public virtual void Swap([AllowNull] ref string x) => x ??= "allowed";
}

/// <summary>Overrides a method that may set the variable to null with one that never does.</summary>
public class FilledText : GappedText
{
    /// <inheritdoc/>
    public override bool TryGet(out string x)
    {
        x = "filled";
        return true;
    }
}

/// <summary>Hides a method that never sets the variable to null with one that may.</summary>
public class HidingGappedText : FullText
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    public new virtual bool TryGet(out string? x)
    {
        x = null;
        return true;
    }
}

/// <summary>Hides a method that may set the variable to null with one that never does.</summary>
public class HidingFullText : GappedText
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    public new virtual bool TryGet(out string x)
    {
        x = "hiding";
        return true;
    }
}

#nullable disable warnings
/// <summary>C# only warns that this class may set the variable to null.</summary>
public class ListedText : GappedText, ITextTry;
#nullable restore warnings

#nullable disable
/// <summary>Says nothing about null.</summary>
public class UnmarkedText
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    public virtual bool TryGet(out string x)
    {
        x = "unmarked";
        return true;
    }

    /// <inheritdoc cref="ITextSwap.Swap"/>
    public virtual void Swap(ref string x) => x = "unmarked";
}
#nullable restore

/// <summary>Sets a variable of its type parameter, and one that an attribute says something about.</summary>
public class TryOf<T>(T value)
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    public virtual bool TryGet(out T x)
    {
        x = value;
        return true;
    }

    /// <inheritdoc cref="ITextSwap.Swap"/>
    public virtual void Swap(ref T x) => x = value;

    /// <inheritdoc cref="ITextSplit.Split"/>
    public virtual void Split(out T[] x) => x = [value];
}

/// <summary>Sets a variable that is never null.</summary>
public class FullTryOf() : TryOf<string>("of");

/// <summary>Sets a variable that may be null.</summary>
public class GappedTryOf() : TryOf<string?>(null);

/// <summary>Sets a number.</summary>
public class NumberTryOf() : TryOf<int>(7);

/// <summary>Says that a variable of its type parameter may be null for one result.</summary>
public class MaybeTryOf<T>
{
    /// <inheritdoc cref="ITextTry.TryGet"/>
    public virtual bool TryGet([MaybeNullWhen(false)] out T x)
    {
        x = default;
        return false;
    }
}

/// <summary>Sets a variable that may be null because of the attribute.</summary>
public class MaybeTextTryOf : MaybeTryOf<string>;

/// <summary>Sets a number, which is never null.</summary>
public class MaybeNumberTryOf : MaybeTryOf<int>;

/// <summary>Says that a variable of its type parameter is never null after a call.</summary>
public class SureTryOf<T>(T value)
{
    /// <inheritdoc cref="ITextSwap.Swap"/>
    public virtual void Swap([NotNull] ref T x) => x ??= value ?? throw new InvalidOperationException("sure");
}

/// <summary>Reads a variable that is never null.</summary>
public class SureTextTryOf() : SureTryOf<string>("sure of");

/// <summary>Reads a variable that may be null.</summary>
public class SureGappedTryOf() : SureTryOf<string?>("sure of");

/// <summary>An attribute says that a variable of its type parameter may be null before a call.</summary>
public class AllowingTryOf<T>
{
    /// <inheritdoc cref="ITextSwap.Swap"/>
    public virtual void Swap([AllowNull] ref T x) { }
}

/// <summary>Takes a variable that may be null because of the attribute.</summary>
public class AllowingTextTryOf : AllowingTryOf<string>;

/// <summary>Has a value that is never null.</summary>
public interface ITextSlot
{
    /// <summary>Gets or sets the value.</summary>
    string Slot { get; set; }
}

/// <summary>Has a value that may be null.</summary>
public interface IGappedTextSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    string? Slot { get; set; }
}

/// <summary>Only takes a value that is never null.</summary>
public interface ITextSink
{
    /// <summary>Sets the value.</summary>
    string Slot { set; }
}

/// <summary>Only takes a value that may be null.</summary>
public interface IGappedTextSink
{
    /// <inheritdoc cref="ITextSink.Slot"/>
    string? Slot { set; }
}

/// <summary>Only gives a value that may be null.</summary>
public interface IGappedTextSource
{
    /// <summary>Gets the value.</summary>
    string? Slot { get; }
}

/// <summary>Has a body for a value that may be null.</summary>
public interface IDefaultGappedTextSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    string? Slot { get => "default"; set { } }
}

/// <summary>Takes null for a value that is never null.</summary>
public interface ILenientTextSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    [AllowNull]
    string Slot { get; set; }
}

/// <summary>Only takes a value, which may not be null although its type says so.</summary>
public interface IStrictTextSink
{
    /// <inheritdoc cref="ITextSink.Slot"/>
    [DisallowNull]
    string? Slot { set; }
}

/// <summary>Its value is never null.</summary>
public class FullSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    public virtual string Slot { get; set; } = "full";
}

/// <summary>Its value may be null.</summary>
public class GappedSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    public virtual string? Slot { get; set; }
}

/// <summary>Its value is never null, although it takes null.</summary>
public class LenientSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    [AllowNull]
    public virtual string Slot { get; set => field = value ?? "lenient"; } = "full";
}

/// <summary>Its value may be null, although it does not take null.</summary>
public class StrictSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    [DisallowNull]
    public virtual string? Slot { get; set; }
}

/// <summary>Only an attribute says that its value may be null, although it does not take null.</summary>
public class MaybeSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    [MaybeNull]
    public virtual string Slot { get; set; }
}

#nullable disable warnings
/// <summary>Only overrides the setter, so its value may still be null. C# only warns.</summary>
public class SetterSlot : GappedSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    public override string Slot { set => base.Slot = value; }
}
#nullable restore warnings

/// <summary>Has a value that may be null and cannot be set.</summary>
public class ReadOnlyGappedSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    public virtual string? Slot => null;
}

/// <summary>Has members that no Silk program can use yet, with other nulls than <see cref="UnusableText"/>.</summary>
public interface IUnusableText
{
    /// <summary>Sets a list.</summary>
    void Fill(out Collections.Generic.List<string> x);

    /// <summary>Has a type parameter.</summary>
    void Fill<T>(T value, out string x);

    /// <summary>Gets or sets a list.</summary>
    Collections.Generic.List<string>? Lines { get; set; }

    /// <summary>Gets or sets a delegate.</summary>
    Action? Done { get; set; }

    /// <summary>Gets a text that is only set while the object is created.</summary>
    string? Name { get; init; }
}

/// <summary>Has members that no Silk program can use yet.</summary>
public class UnusableText
{
    /// <inheritdoc cref="IUnusableText.Fill(out Collections.Generic.List{string})"/>
    public virtual void Fill(out Collections.Generic.List<string>? x) => x = null;

    /// <inheritdoc cref="IUnusableText.Fill{T}(T, out string)"/>
    public virtual void Fill<T>(T value, out string? x) => x = null;

    /// <inheritdoc cref="IUnusableText.Lines"/>
    public virtual Collections.Generic.List<string> Lines { get; set; } = [];

    /// <inheritdoc cref="IUnusableText.Done"/>
    public virtual Action Done { get; set; } = () => { };

    /// <inheritdoc cref="IUnusableText.Name"/>
    public virtual string Name { get; init; } = "name";
}

/// <summary>Only attributes say that its value is never null.</summary>
public class SureSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    [DisallowNull, NotNull]
    public virtual string? Slot { get; set; } = "sure";
}

/// <summary>Does not take null, but no value comes back.</summary>
public class StrictSink
{
    /// <inheritdoc cref="ITextSink.Slot"/>
    [DisallowNull]
    public virtual string? Slot { set { } }
}

/// <summary>Has a path that may be null.</summary>
public interface IWatchedFolder
{
    /// <summary>Gets or sets the path.</summary>
    string? Path { get; set; }
}

#nullable disable warnings
/// <summary>Gets methods from the compiler that call the property of a class in another assembly, which is never null.</summary>
public class WatchedFolder : IO.FileSystemWatcher, IWatchedFolder;

/// <summary>Implements a slot that takes null with one that does not.</summary>
public class NarrowSlot : FullSlot, IGappedTextSlot;

/// <summary>Has a value that may be null, but takes none.</summary>
public interface IStrictTextSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    [DisallowNull]
    string? Slot { get; set; }
}

/// <summary>Implements a slot whose value may be null with one that is never null.</summary>
public class NarrowStrictSlot : FullSlot, IStrictTextSlot;

/// <summary>Takes null, but its value is never null.</summary>
public interface ISureTextSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    [NotNull]
    string? Slot { get; set; }
}

/// <summary>Implements a slot that takes null with one that does not.</summary>
public class NarrowSureSlot : FullSlot, ISureTextSlot;
#nullable restore warnings

/// <summary>Hides a value that may be null with one that is never null.</summary>
public class HidingSlot : GappedSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    public new virtual string Slot { get; set; } = "hiding";
}

#nullable disable
/// <summary>Says nothing about null.</summary>
public class UnmarkedSlot
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    public virtual string Slot { get; set; } = "unmarked";
}
#nullable restore

/// <summary>Has a value of its type parameter.</summary>
public class SlotOf<T>(T value)
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    public virtual T Slot { get; set; } = value;
}

/// <summary>Has a value of its type parameter that may be null, although it does not take null.</summary>
public class MaybeSlotOf<T>
{
    /// <inheritdoc cref="ITextSlot.Slot"/>
    [MaybeNull]
    public virtual T Slot { get; set; }
}

/// <summary>Its value may be null because of the attribute.</summary>
public class MaybeTextSlotOf : MaybeSlotOf<string>;

/// <summary>Its value is never null.</summary>
public class FullSlotOf() : SlotOf<string>("of");

/// <summary>Its value may be null.</summary>
public class GappedSlotOf() : SlotOf<string?>(null);

/// <summary>Has values that are never null.</summary>
public interface ITextTable
{
    /// <summary>Gets or sets a value.</summary>
    string this[int index] { get; set; }
}

/// <summary>Has values that may be null.</summary>
public interface IGappedTextTable
{
    /// <inheritdoc cref="ITextTable.this"/>
    string? this[int index] { get; set; }
}

/// <summary>Hides an indexer that takes no null.</summary>
public interface IHidingTextTable : ITextTable
{
    /// <inheritdoc cref="ITextTable.this"/>
    new string? this[int index] { get; set; }
}

/// <summary>Only takes values that are never null.</summary>
public interface ITextTableSink
{
    /// <summary>Sets a value.</summary>
    string this[int index] { set; }
}

/// <summary>Only takes values that may be null.</summary>
public interface IGappedTextTableSink
{
    /// <inheritdoc cref="ITextTableSink.this"/>
    string? this[int index] { set; }
}

/// <summary>Its values are never null.</summary>
public class FullTable
{
    private string _value = "full";

    /// <inheritdoc cref="ITextTable.this"/>
    public virtual string this[int index] { get => _value; set => _value = value; }
}

/// <summary>Its values may be null.</summary>
public class GappedTable
{
    private string? _value;

    /// <inheritdoc cref="ITextTable.this"/>
    public virtual string? this[int index] { get => _value; set => _value = value; }
}

/// <summary>Has an event whose handler is never null.</summary>
public interface ITextEvent
{
    /// <summary>Is raised.</summary>
    event EventHandler Changed;
}

/// <summary>Has an event that says that its handler may be null, as C# code usually does.</summary>
public class TextEvent
{
    /// <inheritdoc cref="ITextEvent.Changed"/>
    public virtual event EventHandler? Changed;

    /// <summary>Raises the event.</summary>
    public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
}
