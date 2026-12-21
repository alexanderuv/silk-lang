namespace Silk.Compiler.Symbols;

/// <summary>
/// How a function is called.
/// </summary>
internal enum CallKind
{
    /// <summary>A method of the assembly being compiled.</summary>
    ThisAssembly,

    /// <summary>A method or constructor of a .NET type declared in a referenced assembly.</summary>
    OtherAssembly,

    /// <summary>No method: the lowerer replaces the call (see <see cref="FunctionSymbol.Intrinsic"/>).</summary>
    Intrinsic,
}
