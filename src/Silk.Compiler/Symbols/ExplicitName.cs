namespace Silk.Compiler.Symbols;

/// <summary>
/// The name of a member that implements one of an interface explicitly (rule 4.10.6): <c>A.F</c> in
/// <c>override func A.F()</c>. No code finds the member by it.
/// </summary>
/// <param name="Interface">The interface as the program writes it there.</param>
/// <param name="FullInterface">The full name of the interface.</param>
/// <param name="Member">The name of the interface member.</param>
internal sealed record ExplicitName(string Interface, string FullInterface, string Member)
{
    /// <summary>Gets the name of the member in messages.</summary>
    public string Name => $"{Interface}.{Member}";

    /// <summary>
    /// Gets the name that <paramref name="part"/>, the member itself or one of its accessors, has in .NET. It is the one that a
    /// C# compiler gives it.
    /// </summary>
    public string InMetadata(string part) => $"{FullInterface}.{part}";
}
