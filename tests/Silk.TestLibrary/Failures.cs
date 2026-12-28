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

    /// <summary>Has a setter that never returns.</summary>
    public static int Locked
    {
        get => 1;
        [DoesNotReturn]
        set => throw new InvalidOperationException($"locked {value}");
    }
}

/// <summary>Has a method that never returns.</summary>
public interface IFailing
{
    /// <summary>Always throws.</summary>
    [DoesNotReturn]
    void Fail();
}

/// <summary>Has a method that never returns and one that says nothing about that.</summary>
public abstract class FailingBase
{
    /// <summary>Always throws.</summary>
    [DoesNotReturn]
    public abstract void Fail();

    /// <summary>May return.</summary>
    public abstract void Run();
}

#pragma warning disable CS8770 // The method lacks the [DoesNotReturn] of the one that it implements.
/// <summary>Implements a method that never returns without saying so.</summary>
public class QuietFailing : IFailing
{
    /// <summary>Always throws.</summary>
    public virtual void Fail() => throw new InvalidOperationException("quiet");
}
#pragma warning restore CS8770
