namespace System;

/// <summary>
/// Has one method for each way in which its signature can differ from that of the one in <see cref="OtherSignatures"/>, named
/// after what differs.
/// </summary>
public class Signatures
{
    public virtual int Same(string x, int y) => 0;
    public virtual int Count(string x) => 0;
    public virtual int Type(string x) => 0;
    public virtual int LastType(string x, int y) => 0;
    public virtual int Null(string x) => 0;
    public virtual int LastNull(string x, string y) => 0;
    public virtual int ElementNull(string[] x) => 0;
    public virtual int ValueNull(int x) => 0;
    public virtual int RefOrOut(ref int x) => 0;
    public virtual int LastKind(string x, ref int y) => 0;
    public virtual int RefOrIn(ref int x) => 0;
    public virtual int RefOrNot(ref int x) => 0;
    public virtual int In(in int x) => 0;
    public virtual int Vararg(params int[] x) => 0;
    public virtual int Arity() => 0;
    public virtual int Generic<T>(T x) => 0;
    public virtual int Return() => 0;
    public virtual ref int ReturnModifier() => throw new NotSupportedException();
    public virtual int Static() => 0;
    public virtual int this[string x] { get => 0; set { } }
}

/// <summary>Has the methods that those of <see cref="Signatures"/> are compared with.</summary>
public class OtherSignatures
{
    public virtual int Same(string x, int y) => 0;
    public virtual int Count(string x, string y) => 0;
    public virtual int Type(object x) => 0;
    public virtual int LastType(string x, long y) => 0;
    public virtual int Null(string? x) => 0;
    public virtual int LastNull(string x, string? y) => 0;
    public virtual int ElementNull(string?[] x) => 0;
    public virtual int ValueNull(int? x) => 0;
    public virtual int RefOrOut(out int x) => x = 0;
    public virtual int LastKind(string x, out int y) => y = 0;
    public virtual int RefOrIn(in int x) => 0;
    public virtual int RefOrNot(int x) => 0;
    public virtual int In(ref readonly int x) => 0;
    public virtual int Vararg(int[] x) => 0;
    public virtual int Arity<T>() => 0;
    public virtual int Generic<T>(T x) => 0;
    public virtual long Return() => 0;
    public virtual ref readonly int ReturnModifier() => throw new NotSupportedException();
    public static int Static() => 0;
    public virtual int this[string x] => 0;
}
