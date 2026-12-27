using System.Diagnostics.CodeAnalysis;

namespace System;

/// <summary>Methods that say after which results their arguments are not null.</summary>
public class Check
{
    /// <summary>Creates one for a text that is not null.</summary>
    public Check([NotNull] string? text) => Present(text);

    /// <summary>Creates one for a text that is not null.</summary>
    public static Check Create([NotNull] string? text) => new(text);

    /// <summary>Is true only for a value.</summary>
    public static bool IsPresent([NotNullWhen(true)] object? value) => value is not null;

    /// <summary>Is false only for a value.</summary>
    public static bool IsMissing([NotNullWhen(false)] object? value) => value is null;

    /// <summary>Is true only for a number, also passed by a read-only reference.</summary>
    public static bool IsNumber([NotNullWhen(true)] in int? number) => number is not null;

    /// <summary>Throws for null, and otherwise returns the value.</summary>
    public static object Present([NotNull] object? value) => value ?? throw new ArgumentNullException(nameof(value));

    /// <summary>Throws if the first is null, is true only if the second is not, and false only if the third is not.</summary>
    public static bool Three([NotNull] string? first, [NotNullWhen(true)] string? second, [NotNullWhen(false)] string? third)
    {
        Present(first);
        return second is not null && (third is null || second.Length > third.Length);
    }

    /// <summary>Returns no Boolean, so that the attribute means nothing.</summary>
    public static int Count([NotNullWhen(true)] string? text) => text?.Length ?? 0;

    /// <summary>Gives a text for "a".</summary>
    public static bool Find(string name, [NotNullWhen(true)] out string? found) => (found = name == "a" ? "found" : null) is not null;

    /// <summary>Gives a text for "a", with the other attribute.</summary>
    public static bool FindText(string name, [MaybeNullWhen(false)] out string found) => Find(name, out found);

    /// <summary>Is true although it gives null, which the type of the variable says.</summary>
    public static bool FindOptional([MaybeNullWhen(false)] out string? found) => (found = null) is null;

    /// <summary>Is true although it gives null.</summary>
    public static bool FindMaybe([MaybeNull] out string found) => (found = null) is null;

    /// <summary>Gives a text if it is true.</summary>
    public static bool FindSurely([MaybeNull, NotNullWhen(true)] out string found) => (found = "sure") is not null;

    /// <summary>Gives a number if the name is one.</summary>
    public static bool FindNumber(string name, [NotNullWhen(true)] out int? found)
        => (found = int.TryParse(name, out var number) ? number : null) is not null;

    /// <summary>Is true although it gives null, which the type of the variable says.</summary>
    public static bool FindNoNumber([MaybeNullWhen(false)] out int? found) => (found = null) is null;

    /// <summary>Says both about true, so that only what it says about false counts.</summary>
    public static bool Contradict([NotNullWhen(true), MaybeNullWhen(true)] out string found)
    {
        found = "";
        return true;
    }

    /// <summary>Says something about the array that the values are passed in, not about them.</summary>
    public static bool AnyOf([NotNullWhen(true)] params string?[]? items) => items is not null;

    /// <summary>Gives a text for each name that is "a", and is true if both are.</summary>
    public static bool FindBoth(string name, [NotNullWhen(true)] out string? first, string other, [MaybeNullWhen(false)] out string second)
        => Find(name, out first) & Find(other, out second);

    /// <summary>Always gives a text.</summary>
    public static void Make([NotNull] out string? made) => made = "made";

    /// <summary>Replaces null.</summary>
    public static void Fill([NotNull] ref string? text) => text ??= "filled";

    /// <summary>Is true only for a text, whose length it adds to the total.</summary>
    public static bool Add(ref int total, [NotNullWhen(true)] string? text)
    {
        total += text?.Length ?? 0;
        return text is not null;
    }

    /// <summary>Is true only for a text. A class can override it.</summary>
    public virtual bool Accepts([NotNullWhen(true)] string? text) => text is not null;

    /// <summary>Throws for null.</summary>
    protected void Require([NotNull] string? text) => Present(text);

    /// <summary>Returns null only for null.</summary>
    [return: NotNullIfNotNull(nameof(text))]
    public static string? Same(string? text) => text;

    /// <summary>May be null.</summary>
    public string? Note { get; set; }

    /// <summary>Gives <see cref="Note"/> a text.</summary>
    [MemberNotNull(nameof(Note))]
    public void Annotate() => Note = "note";

    /// <summary>Takes a text.</summary>
    public static string Pick(string text) => $"text {text}";

    /// <summary>Takes any object, or null.</summary>
    public static string Pick(object? value) => $"object {value ?? "null"}";

#nullable disable
    /// <summary>Is true only for a text, and says nothing else about null.</summary>
    public static bool IsText([NotNullWhen(true)] string text) => text is not null;

    /// <summary>Is true although it gives null, about which the type of the variable says nothing.</summary>
    public static bool FindUnmarked([MaybeNullWhen(false)] out string found) => (found = null) is null;

    /// <summary>Assigns null without saying so.</summary>
    public static bool Forget(out string text) => (text = null) is null;
#nullable restore
}

/// <summary>Has a method with a body, which a type that implements the interface inherits.</summary>
public interface ICheck
{
    /// <summary>Is true only for a text.</summary>
    bool Tests([NotNullWhen(true)] string? text) => text is not null;
}

/// <summary>Overrides a method with another parameter name and the same attribute.</summary>
public class StrictCheck() : Check("strict")
{
    /// <inheritdoc/>
    public override bool Accepts([NotNullWhen(true)] string? given) => given is { Length: > 1 };
}

/// <summary>Overrides it without the attribute.</summary>
public class LooseCheck() : Check("loose")
{
    /// <inheritdoc/>
    public override bool Accepts(string? given) => true;
}
