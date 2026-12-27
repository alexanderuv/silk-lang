using System.Diagnostics.CodeAnalysis;

namespace System;

/// <summary>Members that take null, or give it, although their types say otherwise. The setters print what they get.</summary>
public class Flow
{
    /// <summary>Gives no null, but takes it.</summary>
    [AllowNull]
    public string Allowed { get => field ?? "none"; set => field = Show("Allowed", value); }

    /// <summary>May give null, but does not take it.</summary>
    [DisallowNull]
    public string? Disallowed { get; set => field = Show("Disallowed", value); }

    /// <summary>May give null, although its type does not say so.</summary>
    [MaybeNull]
    public string Maybe { get; set => field = Show("Maybe", value)!; } = null!;

    /// <summary>Gives no null, although its type says that it may.</summary>
    [NotNull]
    public string? Never { get => field ?? "never"; set => field = Show("Never", value); }

    /// <summary>A static property that gives no null, but takes it.</summary>
    [AllowNull]
    public static string Shared { get => field ?? "shared"; set; }

    /// <summary>An array that takes null, but holds none.</summary>
    [AllowNull]
    public string[] Items { get => field ?? ["item"]; set; }

    /// <summary>A number, to which the attribute means nothing.</summary>
    [AllowNull]
    public int Count { get; set; }

    /// <summary>A number that may be null, to which the attribute means nothing either.</summary>
    [DisallowNull]
    public int? Limit { get; set; }

    /// <summary>A field that takes null.</summary>
    [AllowNull]
    public string AllowedField = "field";

    /// <summary>A field that takes null, but says that it gives none.</summary>
    [AllowNull, NotNull]
    public string TrustedField = "field";

    /// <summary>A static field that takes null.</summary>
    [AllowNull]
    public static string SharedField = "shared";

    /// <summary>A field for a number, to which the attribute means nothing.</summary>
    [AllowNull]
    public int CountField;

    /// <summary>A field for an array that takes null, but holds none.</summary>
    [AllowNull]
    public string[] ItemsField = ["item"];

    /// <summary>A field that does not take null.</summary>
    [DisallowNull]
    public string? DisallowedField;

    /// <summary>A field that may give null.</summary>
    [MaybeNull]
    public string MaybeField;

    /// <summary>A field that gives no null.</summary>
    [NotNull]
    public string? NeverField = "field";

    /// <summary>An indexer that takes null.</summary>
    [AllowNull]
    public string this[int index] { get => Allowed; set => Allowed = Show($"[{index}]", value); }

    /// <summary>An indexer that does not take null.</summary>
    [DisallowNull]
    public string? this[string key] { get => null; set => Show($"[{key}]", value); }

    /// <summary>Takes null for the first parameter only, whatever the types say.</summary>
    public static string Join([AllowNull] string first, [DisallowNull] string? second, [DisallowNull] in string? third)
        => $"{first ?? "null"} {second} {third}";

    /// <summary>Sets a variable to null.</summary>
    public static void Clear(out string? x) => x = null;

    /// <summary>Sets a variable to a text.</summary>
    public static void Fill(out string x) => x = "filled";

    /// <summary>Sets a variable to null after it has printed it.</summary>
    public static void Reset(ref string? x)
    {
        Show("Reset", x);
        x = null;
    }

    /// <summary>Changes a text.</summary>
    public static void Extend(ref string x) => x += "!";

    /// <summary>Clears a text, unlike the next one.</summary>
    public static void Empty(ref string? x) => Reset(ref x);

    /// <summary>Clears any object.</summary>
    public static void Empty(ref object? x) => x = null;

    /// <summary>Takes a text that is not null, although its type says otherwise.</summary>
    public static string Pick([DisallowNull] string? x) => $"text {x}";

    /// <summary>Takes any object, or null.</summary>
    public static string Pick(object? x) => $"object {x ?? "null"}";

    private static string? Show(string name, string? value)
    {
        Console.WriteLine($"{name} = {value ?? "null"}");
        return value;
    }
}

#nullable disable
/// <summary>Members that only say something about null with an attribute.</summary>
public class UnmarkedFlow
{
    /// <summary>Returns no null.</summary>
    [return: NotNull]
    public static string Text() => "text";

    /// <summary>Takes no null.</summary>
    public static string Echo([DisallowNull] string text) => text;

    /// <summary>Gives no null, but takes it.</summary>
    [NotNull]
    public string Never { get => field ?? "never"; set; }

    /// <summary>May give null, but does not take it.</summary>
    [DisallowNull]
    public string Disallowed { get; set; }

    /// <summary>A field that may give null, but does not take it.</summary>
    [DisallowNull]
    public string DisallowedField;

    /// <summary>A field that takes null, and says so.</summary>
    [AllowNull]
    public string AllowedField;
}
#nullable restore

/// <summary>Members that a class can override.</summary>
public class FlowBase
{
    /// <summary>Gives no null, but takes it.</summary>
    [AllowNull]
    public virtual string Allowed { get => field ?? "none"; set; }

    /// <summary>May be null.</summary>
    public virtual string? Open { get; set; }

    /// <summary>Is never null.</summary>
    public virtual string Closed { get; set; } = "closed";

    /// <summary>Takes null for the first parameter only.</summary>
    public virtual string Join([AllowNull] string first, [DisallowNull] string? second) => $"{first ?? "null"} {second}";

    /// <summary>Sets a property to null.</summary>
    public static void Clear(FlowBase flow) => flow.Allowed = null;
}

/// <summary>Overrides only getters.</summary>
public class FlowGetters : FlowBase
{
    /// <inheritdoc/>
    public override string Allowed => "getter";

    /// <inheritdoc/>
    public override string Open => "getter";
}

/// <summary>Overrides only a setter, which takes null, unlike the one that it overrides.</summary>
public class FlowSetter : FlowBase
{
    /// <inheritdoc/>
    [AllowNull]
    public override string Closed { set => base.Closed = value ?? "was null"; }
}

/// <summary>Members that a class can implement.</summary>
public interface IFlow
{
    /// <inheritdoc cref="Flow.Allowed"/>
    [AllowNull]
    string Allowed { get; set; }

    /// <inheritdoc cref="Flow.Disallowed"/>
    [DisallowNull]
    string? Disallowed { get; set; }
}

/// <summary>Has the same properties without the attributes, so what they take differs.</summary>
public interface IPlainFlow
{
    /// <inheritdoc cref="Flow.Allowed"/>
    string Allowed { get; set; }

    /// <inheritdoc cref="Flow.Disallowed"/>
    string? Disallowed { get; set; }
}

/// <summary>Has one of them with its attribute.</summary>
public interface ILenientFlow
{
    /// <inheritdoc cref="Flow.Allowed"/>
    [AllowNull]
    string Allowed { get; set; }
}

/// <summary>Has a body for one of them.</summary>
public interface IDefaultFlow
{
    /// <inheritdoc cref="Flow.Allowed"/>
    [AllowNull]
    string Allowed { get => "default"; set => Console.WriteLine($"default = {value ?? "null"}"); }
}

/// <summary>Has a body for the same property without the attribute.</summary>
public interface IDefaultPlainFlow
{
    /// <inheritdoc cref="Flow.Allowed"/>
    string Allowed { get => "plain"; set => Console.WriteLine($"plain = {value}"); }
}

/// <summary>Has an indexer that takes null.</summary>
public interface IFlowTable
{
    /// <summary>Gives no null, but takes it.</summary>
    [AllowNull]
    string this[int index] { get; set; }
}

/// <summary>Has one that does not.</summary>
public interface IPlainFlowTable
{
    /// <summary>Is never null.</summary>
    string this[int index] { get; set; }
}

/// <summary>Has both of each, and lists those with the attributes first.</summary>
public interface IFlowFirst : IFlow, IPlainFlow, IFlowTable, IPlainFlowTable;

/// <summary>Has both of each, and lists those with the attributes last.</summary>
public interface IFlowLast : IPlainFlow, IFlow, IPlainFlowTable, IFlowTable;

/// <summary>A struct whose property and field take null.</summary>
public struct FlowValue
{
    /// <inheritdoc cref="Flow.Allowed"/>
    [AllowNull]
    public string Allowed { readonly get => field ?? "none"; set; }

    /// <inheritdoc cref="Flow.AllowedField"/>
    [AllowNull]
    public string Text;
}

/// <summary>Holds such a struct in a property.</summary>
public class FlowHolder
{
    /// <summary>Gets or sets the struct.</summary>
    public FlowValue Value { get; set; }
}

/// <summary>Says that <c>ToString()</c> may return null.</summary>
public interface IQuiet
{
    /// <summary>Returns a text or null.</summary>
    string? ToString();
}

/// <summary>Its <c>ToString()</c> returns null, and says so.</summary>
public class Quiet : IQuiet, IComparable
{
    /// <summary>Returns an object of this class as one of the interface.</summary>
    public static IQuiet Create() => new Quiet();

    /// <inheritdoc/>
    public int CompareTo(object? obj) => 0;

    /// <inheritdoc/>
    public override string? ToString() => null;
}

/// <summary>Inherits that method.</summary>
public class QuietChild : Quiet;
