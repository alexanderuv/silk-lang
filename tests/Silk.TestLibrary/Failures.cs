using System.Diagnostics.CodeAnalysis;

namespace System;

/// <summary>Methods that say that they never return.</summary>
public static class Failures
{
    /// <summary>Always throws.</summary>
    [DoesNotReturn]
    public static void Stop(string message) => throw new InvalidOperationException(message);

#pragma warning disable CS8763 // A method marked [DoesNotReturn] should not return.
    /// <summary>Returns a value, so that the attribute means nothing.</summary>
    [DoesNotReturn]
    public static int Compute() => 7;

    /// <summary>Returns although it says that it does not.</summary>
    [DoesNotReturn]
    public static void Lie()
    {
    }
#pragma warning restore CS8763

    /// <summary>Throws an exception that this library declares.</summary>
    public static void BreakDown(string message) => throw new BreakdownException(message, 7);

    /// <summary>Has a setter that never returns.</summary>
    public static int Locked
    {
        get => 1;
        [DoesNotReturn]
        set => throw new InvalidOperationException($"locked {value}");
    }
}

/// <summary>An exception that .NET does not have.</summary>
public class BreakdownException(string message, int code) : Exception(message)
{
    /// <summary>Gets the code of the failure.</summary>
    public int Code { get; } = code;
}

/// <summary>Has a method that never returns.</summary>
public interface IFailing
{
    /// <summary>Always throws.</summary>
    [DoesNotReturn]
    void Fail();
}

#pragma warning disable CS8770 // These lack the [DoesNotReturn] of the method that they implement.
/// <summary>Implements a method that never returns without saying so.</summary>
public class QuietFailing : IFailing
{
    /// <summary>Always throws.</summary>
    public virtual void Fail() => throw new InvalidOperationException("quiet");
}

/// <summary>Has a method like that of the interface, but not the interface.</summary>
public class QuietBase
{
    /// <summary>Always throws.</summary>
    public void Fail() => throw new InvalidOperationException("base");
}

/// <summary>Has the interface and inherits the method.</summary>
public class QuieterFailing : QuietBase, IFailing;
#pragma warning restore CS8770

/// <summary>Has a method that may return.</summary>
public interface IClosing
{
    /// <summary>May return.</summary>
    void Close();
}

/// <summary>Never returns from its methods, and says so.</summary>
public class LoudFailing
{
    /// <summary>Always throws.</summary>
    [DoesNotReturn]
    public virtual void Fail() => throw new InvalidOperationException("loud");

    /// <summary>Always throws.</summary>
    [DoesNotReturn]
    public void Close() => throw new InvalidOperationException("closed");
}

/// <summary>Has the interface and inherits the method that never returns.</summary>
public class LoudClosing : LoudFailing, IClosing;
