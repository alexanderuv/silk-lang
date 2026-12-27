namespace System;

/// <summary>Methods that take null.</summary>
public interface ITagger
{
    /// <summary>Tags a text.</summary>
    string Tag(string? text);
}

/// <summary>A method that takes nulls in an array.</summary>
public interface IJoiner
{
    /// <summary>Joins the texts.</summary>
    string Join(string?[] texts);
}

/// <summary>Has the methods of the interfaces, but says that they take no null.</summary>
public class Tagger
{
    /// <summary>Tags a text.</summary>
    public virtual string Tag(string text) => $"tagged {text ?? "null"}";

    /// <summary>Joins the texts.</summary>
    public virtual string Join(string[] texts) => $"joined {texts.Length}";
}

/// <summary>A method with a body that takes null.</summary>
public interface ILabeler
{
    /// <summary>Labels a text.</summary>
    string Label(string? text) => $"labeled {text ?? "null"}";
}

/// <summary>Gives it another body, which no program can call.</summary>
public interface ILoudLabeler : ILabeler
{
    string ILabeler.Label(string? text) => $"LABELED {text ?? "null"}";
}

/// <summary>Has a method like the default, but says that it takes no null.</summary>
public class LabelMaker
{
    /// <summary>Labels a text.</summary>
    public virtual string Label(string text) => $"made {text ?? "null"}";
}

#nullable disable
/// <summary>Says nothing about null.</summary>
public interface ITexter
{
    /// <summary>Gives a text.</summary>
    string Text(string text);
}

/// <summary>Has the method of the interface, and says nothing about null either.</summary>
public class LooseText
{
    /// <summary>Gives a text.</summary>
    public virtual string Text(string text) => $"loose {text ?? "null"}";
}
#nullable restore

/// <summary>Has a method like that of the interface, and says only with an attribute that it takes no null.</summary>
public class StrictTagger
{
    /// <summary>Tags a text.</summary>
    public virtual string Tag([System.Diagnostics.CodeAnalysis.DisallowNull] string? text) => $"strict {text ?? "null"}";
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

/// <summary>Takes no null again.</summary>
#pragma warning disable CS8765 // The nulls differ.
public class SevereTagger : LenientTagger
{
    /// <inheritdoc/>
    public override string Tag(string text) => $"severe {text ?? "null"}";
}
#pragma warning restore CS8765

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

/// <summary>Implements it for every type argument.</summary>
public class FilerOf<T> : IFiler
{
    /// <inheritdoc/>
    public string? Name { get; set; }

    /// <inheritdoc/>
    public virtual string File(string name, int number) => $"filed {name ?? "null"} of {typeof(T).Name}";

    /// <inheritdoc/>
    public string Give() => "";
}
#pragma warning restore CS8766, CS8767

/// <summary>Extends a constructed class.</summary>
public class TextFiler : FilerOf<string>;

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

/// <summary>Overrides a member beside the explicit implementation.</summary>
public class StricterFiler : CarefulFiler
{
    /// <inheritdoc/>
    public override string File(string name, int number) => $"stricter {name ?? "null"}";
}

/// <summary>Implements the interface with a method that only calls another one, and passes it the null.</summary>
public class RelayingFiler : CarefulFiler, IFiler
{
    string IFiler.File(string? name, int number) => File(name!, number);
}

/// <summary>Implements the interface explicitly with a method that no class can override.</summary>
public class RelayingTagger : ITagger
{
    /// <summary>Tags a text.</summary>
    public string Tag(string text) => $"{text.Length}";

    string ITagger.Tag(string? text) => Tag(text!);
}

/// <summary>Implements the interface explicitly with the method of the base class, which this class overrides.</summary>
public class BaseTagger : Tagger, ITagger
{
    /// <inheritdoc/>
    public override string Tag(string text) => $"base {text}";

    string ITagger.Tag(string? text) => base.Tag(text!);
}

/// <summary>Hides a member that implements the interface.</summary>
public class RenewedFiler : Filer
{
    /// <summary>Files under a name.</summary>
    public new virtual string File(string name, int number) => $"renewed {name ?? "null"}";
}

/// <summary>Has a default for a member like that of the class.</summary>
public interface IDefaultFiler
{
    /// <summary>Files under a name or none.</summary>
    string File(string? name, int number) => $"default {name ?? "null"}";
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
