namespace System;

/// <summary>Sets a variable.</summary>
public interface IOutProbe
{
    /// <summary>Sets <paramref name="x"/>.</summary>
    string Probe(out string x);
}

/// <summary>Changes a variable.</summary>
public interface IRefProbe
{
    /// <summary>Changes <paramref name="x"/>.</summary>
    string Probe(ref string x);
}

/// <summary>Reads a variable.</summary>
public interface IInProbe
{
    /// <summary>Reads <paramref name="x"/>.</summary>
    string Probe(in string x);
}

/// <summary>Reads a variable, and lets the caller say that it is one.</summary>
public interface IReadOnlyProbe
{
    /// <inheritdoc cref="IInProbe.Probe"/>
    string Probe(ref readonly string x);
}

/// <summary>Has a body for the member, which no method with another kind of reference may replace.</summary>
public interface IDefaultOutProbe
{
    /// <inheritdoc cref="IOutProbe.Probe"/>
    string Probe(out string x) => x = "IDefaultOutProbe";
}

/// <inheritdoc cref="IDefaultOutProbe"/>
public interface IDefaultRefProbe
{
    /// <inheritdoc cref="IRefProbe.Probe"/>
    string Probe(ref string x) => x = "IDefaultRefProbe";
}

/// <inheritdoc cref="IDefaultOutProbe"/>
public interface IDefaultInProbe
{
    /// <inheritdoc cref="IInProbe.Probe"/>
    string Probe(in string x) => "IDefaultInProbe";
}

/// <summary>Has a body for the member of another interface.</summary>
public interface IOutProbeWithBody : IOutProbe
{
    string IOutProbe.Probe(out string x) => x = "IOutProbeWithBody";
}

/// <inheritdoc cref="IOutProbeWithBody"/>
public interface IRefProbeWithBody : IRefProbe
{
    string IRefProbe.Probe(ref string x) => x = "IRefProbeWithBody";
}

/// <summary>Has a method with a <c>ref</c> parameter.</summary>
public class RefProbe
{
    /// <inheritdoc cref="IRefProbe.Probe"/>
    public virtual string Probe(ref string x) => x = "RefProbe";
}

/// <summary>Has a method with an <c>out</c> parameter.</summary>
public class OutProbe
{
    /// <inheritdoc cref="IOutProbe.Probe"/>
    public virtual string Probe(out string x) => x = "OutProbe";
}

/// <summary>Overrides the method. A test changes a copy of this one.</summary>
public class OverridingOutProbe : OutProbe
{
    /// <inheritdoc/>
    public override string Probe(out string x) => x = "OverridingOutProbe";
}

/// <summary>Has a method with an <c>in</c> parameter.</summary>
public class InProbe
{
    /// <inheritdoc cref="IInProbe.Probe"/>
    public virtual string Probe(in string x) => "InProbe";
}

/// <summary>Has a method with a <c>ref readonly</c> parameter.</summary>
public class ReadOnlyProbe
{
    /// <inheritdoc cref="IInProbe.Probe"/>
    public virtual string Probe(ref readonly string x) => "ReadOnlyProbe";
}

/// <summary>Has a method that is not virtual.</summary>
public class PlainRefProbe
{
    /// <inheritdoc cref="IRefProbe.Probe"/>
    public string Probe(ref string x) => x = "PlainRefProbe";
}

/// <summary>Overrides the method.</summary>
public class OverridingRefProbe : RefProbe
{
    /// <inheritdoc/>
    public override string Probe(ref string x) => x = "OverridingRefProbe";
}

/// <summary>Adds an overload, which .NET would also run for the other.</summary>
public class OutOverRefProbe : RefProbe
{
    /// <inheritdoc cref="IOutProbe.Probe"/>
    public virtual string Probe(out string x) => x = "OutOverRefProbe";
}

/// <summary>Has methods that are alike in .NET if <typeparamref name="T"/> is <c>string</c>. It then runs the one that was added last.</summary>
public class RefOrOutProbe<T>
{
    /// <summary>Changes <paramref name="x"/>.</summary>
    public virtual string Probe(ref T x) => "RefOrOutProbe.ref";

    /// <inheritdoc cref="IOutProbe.Probe"/>
    public virtual string Probe(out string x) => x = "RefOrOutProbe.out";
}

/// <summary>Has both methods for texts.</summary>
public class TextRefOrOutProbe : RefOrOutProbe<string>;

/// <summary>Overrides the method that .NET does not run.</summary>
public class RefOverRefOrOutProbe<T> : RefOrOutProbe<T>
{
    /// <inheritdoc/>
    public override string Probe(ref T x) => "RefOverRefOrOutProbe.ref";
}

/// <summary>Has both methods for texts.</summary>
public class TextRefOverRefOrOutProbe : RefOverRefOrOutProbe<string>;

/// <summary>Adds a method before it overrides one, which has its place from the base class.</summary>
public class OutThenRefProbe<T> : RefProbeOf<T>
{
    /// <inheritdoc cref="IOutProbe.Probe"/>
    public virtual string Probe(out string x) => x = "OutThenRefProbe.out";

    /// <inheritdoc/>
    public override string Probe(ref T x) => "OutThenRefProbe.ref";
}

/// <summary>Has both methods for texts.</summary>
public class TextOutThenRefProbe : OutThenRefProbe<string>;

/// <summary>Has an override that the C# compiler gives a place of its own, because .NET would take it for another method.</summary>
public class RefOverBothProbe<T> : TextAndOutProbe<T>
{
    /// <inheritdoc/>
    public override string Probe(ref string x) => "RefOverBothProbe.ref";
}

/// <summary>Has both methods for texts.</summary>
public class TextRefOverBothProbe : RefOverBothProbe<string>;

/// <summary>Adds a method that .NET does not tell from the others if <typeparamref name="T"/> is <c>string</c>.</summary>
public class TextAndOutProbe<T> : OutOverRefProbe
{
    /// <summary>Sets <paramref name="x"/>.</summary>
    public virtual string Probe(out T x)
    {
        x = default!;
        return "TextAndOutProbe.out";
    }
}

/// <summary>Has a method with the type parameter.</summary>
public class OutProbeOf<T>
{
    /// <summary>Sets <paramref name="x"/>.</summary>
    public virtual string Probe(out T x)
    {
        x = default!;
        return "OutProbeOf";
    }
}

/// <summary>Adds a method that may set the text to null.</summary>
public class GappedOverOutProbe<T> : OutProbeOf<T>
{
    /// <summary>Sets <paramref name="x"/> to null.</summary>
    public virtual string Probe(out string? x)
    {
        x = null;
        return "GappedOverOutProbe";
    }
}

/// <summary>Overrides the method that .NET does not run.</summary>
public class OutOverGappedProbe<T> : GappedOverOutProbe<T>
{
    /// <inheritdoc/>
    public override string Probe(out T x)
    {
        x = default!;
        return "OutOverGappedProbe";
    }
}

/// <summary>Has both methods for texts.</summary>
public class TextOutOverGappedProbe : OutOverGappedProbe<string>;

/// <summary>Creates a value.</summary>
public interface IOutMaker
{
    /// <summary>Creates a value and sets <paramref name="x"/>.</summary>
    object Make(out string x);
}

/// <summary>Has methods that .NET does not tell apart if <typeparamref name="T"/> is <c>string</c>.</summary>
public class RefOrOutMaker<T>
{
    /// <summary>Creates a value and changes <paramref name="x"/>.</summary>
    public virtual object Make(ref T x) => "RefOrOutMaker.ref";

    /// <summary>Creates a value and sets <paramref name="x"/> to null.</summary>
    public virtual object Make(out string? x)
    {
        x = null;
        return "RefOrOutMaker.out";
    }
}

/// <summary>Overrides the method that .NET runs with one that has a more derived type and never sets the text to null.</summary>
public class FullMaker : RefOrOutMaker<string>
{
    /// <inheritdoc cref="IOutMaker.Make"/>
    public override string Make(out string x) => x = "FullMaker";
}

/// <summary>Has methods of which .NET runs one that may set the text to null.</summary>
public class RefOrGappedOutProbe<T>
{
    /// <summary>Changes <paramref name="x"/>.</summary>
    public virtual string Probe(ref T x) => "RefOrGappedOutProbe.ref";

    /// <summary>Sets <paramref name="x"/> to null.</summary>
    public virtual string Probe(out string? x)
    {
        x = null;
        return "RefOrGappedOutProbe.out";
    }
}

/// <summary>Has both methods for texts.</summary>
public class TextRefOrGappedOutProbe : RefOrGappedOutProbe<string>;

/// <summary>Has methods of which .NET runs the one that never sets the text to null.</summary>
public class GappedTextRefOrOutProbe : RefOrOutProbe<string?>;

/// <summary>Has a method with the type parameter.</summary>
public class RefProbeOf<T>
{
    /// <summary>Changes <paramref name="x"/>.</summary>
    public virtual string Probe(ref T x) => "RefProbeOf";
}

/// <summary>Has the method for a text.</summary>
public class TextRefProbe : RefProbeOf<string>;

/// <summary>Implements the interface explicitly, beside a method that does not.</summary>
public class ExplicitOutProbe : RefProbe, IOutProbe
{
    string IOutProbe.Probe(out string x) => x = "ExplicitOutProbe";
}

/// <summary>Lists the interface itself, so that .NET runs the method in every program.</summary>
public class ListedOutProbe : IDefaultOutProbe
{
    /// <inheritdoc cref="IRefProbe.Probe"/>
    public virtual string Probe(ref string x) => x = "ListedOutProbe";
}

/// <summary>Leaves the method to its subclasses.</summary>
public abstract class AbstractRefProbe
{
    /// <inheritdoc cref="IRefProbe.Probe"/>
    public abstract string Probe(ref string x);
}

/// <summary>Adds a method that does not hide the one of the base class.</summary>
public abstract class InOverAbstractRefProbe : AbstractRefProbe
{
    /// <inheritdoc cref="IInProbe.Probe"/>
    public virtual string Probe(in string x) => "in";
}

/// <summary>Overrides the method of the base class of its base class.</summary>
public abstract class RefOverInProbe : InOverAbstractRefProbe
{
    /// <inheritdoc/>
    public override string Probe(ref string x) => x = "ref";
}

/// <summary>Calls the members of the interfaces.</summary>
public static class Probes
{
    /// <summary>Gets the text that <paramref name="maker"/> sets.</summary>
    public static string Run(IOutMaker maker)
    {
        maker.Make(out var x);
        return x;
    }

    /// <summary>Gets what <paramref name="probe"/> returns.</summary>
    public static string Run(IOutProbe probe) => probe.Probe(out _);

    /// <inheritdoc cref="Run(IOutProbe)"/>
    public static string Run(IDefaultOutProbe probe) => probe.Probe(out _);

    /// <inheritdoc cref="Run(IOutProbe)"/>
    public static string Run(IDefaultRefProbe probe)
    {
        var x = "";
        return probe.Probe(ref x);
    }

    /// <inheritdoc cref="Run(IOutProbe)"/>
    public static string Run(IRefProbe probe)
    {
        var x = "";
        return probe.Probe(ref x);
    }

    /// <inheritdoc cref="Run(IOutProbe)"/>
    public static string Run(IInProbe probe) => probe.Probe("");

    /// <inheritdoc cref="Run(IOutProbe)"/>
    public static string Run(IReadOnlyProbe probe)
    {
        var x = "";
        return probe.Probe(in x);
    }

    /// <inheritdoc cref="Run(IOutProbe)"/>
    public static string Run(IDefaultInProbe probe) => probe.Probe("");
}
