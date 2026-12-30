namespace System;

/// <summary>Methods that take null.</summary>
public interface ITagger
{
    /// <summary>Tags a text.</summary>
    string Tag(string? text);
}

/// <summary>Has the method of the interface, but says that it takes no null.</summary>
public class Tagger
{
    /// <summary>Tags a text.</summary>
    public virtual string Tag(string text) => $"tagged {text ?? "null"}";
}

/// <summary>A method with a body that takes null.</summary>
public interface ILabeler
{
    /// <summary>Labels a text.</summary>
    string Label(string? text) => $"labeled {text ?? "null"}";
}

/// <summary>Has a method like the default, but says that it takes no null.</summary>
public class LabelMaker
{
    /// <summary>Labels a text.</summary>
    public virtual string Label(string text) => $"made {text ?? "null"}";
}

/// <summary>Overloads that differ in what may be null.</summary>
public static class NullPicker
{
    /// <summary>Takes a value.</summary>
    public static string Pick(int value) => "int";

    /// <summary>Takes a value or null.</summary>
    public static string Pick(int? value) => "int?";

    /// <summary>Takes a text or null.</summary>
    public static string Show(string? value) => "string?";

    /// <summary>Takes any value or null.</summary>
    public static string Show(object? value) => "object?";

    /// <summary>Takes a text or null.</summary>
    public static string Either(string? value) => "string?";

    /// <summary>Takes a number or null.</summary>
    public static string Either(int? value) => "int?";

    /// <summary>Takes no null.</summary>
    public static string Sure(string value) => "string";

    /// <summary>Takes a number or null.</summary>
    public static string Sure(int? value) => "int?";
}

/// <summary>Overrides the method with one that takes null.</summary>
public class LenientTagger : Tagger
{
    /// <inheritdoc/>
    public override string Tag(string? text) => $"lenient {text ?? "null"}";
}

/// <summary>Hides the method with another one.</summary>
public class RetaggedTagger : LenientTagger
{
    /// <summary>Tags a text.</summary>
    public new virtual string Tag(string text) => $"new {text ?? "null"}";
}

/// <summary>Files under a name, and has a name that can be changed.</summary>
public interface IFiler
{
    /// <summary>Gets or sets the name.</summary>
    string? Name { get; set; }

    /// <summary>Files under a name or none.</summary>
    string File(string? name, int number);

    /// <summary>Gives a name.</summary>
    string Give();
}

/// <summary>Implements the interface with members that say something else about null, which C# only warns about.</summary>
#pragma warning disable CS8766, CS8767 // The nulls differ.
public class Filer : IFiler
{
    /// <inheritdoc/>
    public virtual string Name { get; set; } = "filer";

    /// <inheritdoc/>
    public virtual string File(string name, int number) => $"filed {name ?? "null"}";

    /// <inheritdoc/>
    public virtual string? Give() => null;
}
#pragma warning restore CS8766, CS8767

/// <summary>Implements the interface explicitly, and keeps null from the members of its own.</summary>
public class CarefulFiler : IFiler
{
    /// <inheritdoc cref="IFiler.Name"/>
    public virtual string Name { get; set; } = "careful";

    string? IFiler.Name { get => Name; set => Name = value ?? "none"; }

    /// <inheritdoc cref="IFiler.File"/>
    public virtual string File(string name, int number) => $"careful {name}";

    string IFiler.File(string? name, int number) => File(name ?? "none", number);

    /// <inheritdoc cref="IFiler.Give"/>
    public virtual string? Give() => null;

    string IFiler.Give() => Give() ?? "none";
}

/// <summary>Implements the interface with another method than its own.</summary>
public class RenamedFiler : CarefulFiler, IFiler
{
    string IFiler.File(string? name, int number) => FileAny(name, number);

    /// <summary>Files under a name or none.</summary>
    public virtual string FileAny(string? name, int number) => $"any {name ?? "null"}";
}

/// <summary>Implements the interface with methods that only call other ones, and pass them the null.</summary>
public class RelayingFiler : CarefulFiler, IFiler
{
    string? IFiler.Name { get => base.Name; set => Name = value!; }

    string IFiler.File(string? name, int number) => File(name!, number);
}

/// <summary>Implements the interface with methods that only call those of the base class, and none that overrides them.</summary>
public class LoyalFiler : CarefulFiler, IFiler
{
    string? IFiler.Name { get => base.Name; set => base.Name = value!; }

    string IFiler.File(string? name, int number) => FileLoyally(name, number);

    string IFiler.Give() => GiveLoyally();

    private string FileLoyally(string? name, int number) => base.File(name!, number);

    /// <summary>Gives the name of the base class.</summary>
    protected virtual string GiveLoyally() => base.Give()!;
}

/// <summary>Has nothing but explicit implementations.</summary>
public class HiddenFiler : IFiler
{
    string? IFiler.Name { get; set; }

    string IFiler.File(string? name, int number) => $"hidden {name ?? "null"}";

    string IFiler.Give() => "";
}

#nullable disable
/// <summary>Says nothing about null.</summary>
public interface ILooseFiler
{
    /// <summary>Stores a text.</summary>
    string Store(string text);
}
#nullable restore

/// <summary>Says that it takes no null, about which C# does not warn.</summary>
public class LooseFiler : ILooseFiler
{
    /// <inheritdoc/>
    public virtual string Store(string text) => $"stored {text ?? "null"}";
}

internal interface IHiddenTagger
{
    string Tag(string? text);
}

/// <summary>Implements an interface that no other assembly can use.</summary>
#pragma warning disable CS8767 // The nulls differ.
public class HiddenTagger : IHiddenTagger
{
    /// <summary>Tags a text.</summary>
    public virtual string Tag(string text) => text;
}
#pragma warning restore CS8767
