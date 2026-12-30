namespace Silk.Compiler.Symbols;

/// <summary>The results of a call after which something holds.</summary>
[Flags]
internal enum CallResults
{
    None = 0,

    True = 1,

    False = 2,

    /// <summary>After any result, also if the function returns no <c>Bool</c>.</summary>
    Any = True | False,
}
