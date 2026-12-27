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
