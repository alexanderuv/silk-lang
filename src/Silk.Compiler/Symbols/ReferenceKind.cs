namespace Silk.Compiler.Symbols;

/// <summary>Whether a parameter is a reference to a variable of the caller, and of which kind.</summary>
internal enum ReferenceKind
{
    None,

    Ref,

    /// <summary>An <c>out</c> parameter of a .NET method, which assigns the variable before it returns.</summary>
    Out,

    /// <summary>An <c>in</c> or <c>ref readonly</c> parameter of a .NET method, which only reads it.</summary>
    In,
}
