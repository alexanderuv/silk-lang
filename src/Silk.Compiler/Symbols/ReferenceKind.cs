namespace Silk.Compiler.Symbols;

/// <summary>
/// Whether a parameter is a reference to a variable of the caller, and what the function does with it.
/// </summary>
internal enum ReferenceKind
{
    /// <summary>The parameter holds a value.</summary>
    None,

    /// <summary>A <c>ref</c> parameter, whose variable the function may read and assign.</summary>
    Ref,

    /// <summary>An <c>out</c> parameter of a .NET method, which assigns the variable before it returns.</summary>
    Out,

    /// <summary>An <c>in</c> or <c>ref readonly</c> parameter of a .NET method, which only reads the variable.</summary>
    In,
}
