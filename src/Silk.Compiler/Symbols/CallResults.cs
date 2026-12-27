namespace Silk.Compiler.Symbols;

/// <summary>
/// The results of a call after which something holds.
/// </summary>
[Flags]
internal enum CallResults
{
    /// <summary>After none.</summary>
    None = 0,

    /// <summary>After <c>true</c>.</summary>
    True = 1,

    /// <summary>After <c>false</c>.</summary>
    False = 2,

    /// <summary>After any result, also if the function returns no <c>Bool</c>.</summary>
    Any = True | False,
}
