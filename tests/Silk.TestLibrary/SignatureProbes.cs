namespace System;

/// <summary>Has one method for each way in which the signature of the one in <see cref="OtherSignatures"/> can differ.</summary>
public class Signatures
{
    /// <summary>Is the same.</summary>
    public virtual int Same(string x, int y) => 0;

    /// <summary>Has fewer parameters.</summary>
    public virtual int Count(string x) => 0;

    /// <summary>Has another type.</summary>
    public virtual int Type(string x) => 0;

    /// <summary>Differs in null.</summary>
    public virtual int Null(string x) => 0;

    /// <summary>Differs in null for the elements.</summary>
    public virtual int ElementNull(string[] x) => 0;

    /// <summary>Differs in null for a value type.</summary>
    public virtual int ValueNull(int x) => 0;

    /// <summary>Takes a variable that the method sets.</summary>
    public virtual int RefOrOut(ref int x) => 0;

    /// <summary>Takes a variable that the method may change.</summary>
    public virtual int RefOrIn(ref int x) => 0;

    /// <summary>Reads a variable.</summary>
    public virtual int In(in int x) => 0;

    /// <summary>Takes a variable.</summary>
    public virtual int RefOrNot(ref int x) => 0;

    /// <summary>Takes any number of arguments.</summary>
    public virtual int Vararg(params int[] x) => 0;

    /// <summary>Has no type parameter.</summary>
    public virtual int Arity() => 0;

    /// <summary>Has a type parameter.</summary>
    /// <typeparam name="T">Any type.</typeparam>
    public virtual int Generic<T>(T x) => 0;

    /// <summary>Returns another type.</summary>
    public virtual int Return() => 0;

    /// <summary>Returns a variable.</summary>
    public virtual ref int ReturnModifier() => throw new NotSupportedException();

    /// <summary>Is not static.</summary>
    public virtual int Static() => 0;
}

/// <summary>Has the methods that those of <see cref="Signatures"/> are compared with.</summary>
public class OtherSignatures
{
    /// <inheritdoc cref="Signatures.Same"/>
    public virtual int Same(string x, int y) => 0;

    /// <inheritdoc cref="Signatures.Count"/>
    public virtual int Count(string x, string y) => 0;

    /// <inheritdoc cref="Signatures.Type"/>
    public virtual int Type(object x) => 0;

    /// <inheritdoc cref="Signatures.Null"/>
    public virtual int Null(string? x) => 0;

    /// <inheritdoc cref="Signatures.ElementNull"/>
    public virtual int ElementNull(string?[] x) => 0;

    /// <inheritdoc cref="Signatures.ValueNull"/>
    public virtual int ValueNull(int? x) => 0;

    /// <inheritdoc cref="Signatures.RefOrOut"/>
    public virtual int RefOrOut(out int x) => x = 0;

    /// <inheritdoc cref="Signatures.RefOrIn"/>
    public virtual int RefOrIn(in int x) => 0;

    /// <inheritdoc cref="Signatures.In"/>
    public virtual int In(ref readonly int x) => 0;

    /// <inheritdoc cref="Signatures.RefOrNot"/>
    public virtual int RefOrNot(int x) => 0;

    /// <inheritdoc cref="Signatures.Vararg"/>
    public virtual int Vararg(int[] x) => 0;

    /// <inheritdoc cref="Signatures.Generic"/>
    public virtual int Arity<T>() => 0;

    /// <inheritdoc cref="Signatures.Generic"/>
    public virtual int Generic<T>(T x) => 0;

    /// <inheritdoc cref="Signatures.Return"/>
    public virtual long Return() => 0;

    /// <inheritdoc cref="Signatures.ReturnModifier"/>
    public virtual ref readonly int ReturnModifier() => throw new NotSupportedException();

    /// <inheritdoc cref="Signatures.Static"/>
    public static int Static() => 0;
}

/// <summary>Has a method with the type parameter.</summary>
public class SignatureOf<T>
{
    /// <inheritdoc cref="Signatures.Type"/>
    public virtual T Type(T x) => x;
}

/// <summary>Has the method for a text, and one of its own.</summary>
public class TextSignature : SignatureOf<string>
{
    /// <summary>Hides the one of the base class.</summary>
    public new virtual string Type(string x) => x;
}
