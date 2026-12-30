namespace Silk.Compiler.Symbols;

/// <summary>
/// The name of a member that implements one of an interface explicitly, such as <c>A.F</c> in
/// <c>override func A.F()</c>. No code finds the member by it.
/// </summary>
/// <param name="Interface">The interface as the program writes it there.</param>
internal sealed record ExplicitName(string Interface, string FullInterface, string Member)
{
    /// <summary>Gets the name of the member in messages.</summary>
    public string Name => $"{Interface}.{Member}";

    /// <summary>
    /// Gets the name in .NET of <paramref name="part"/>, the member or one of its accessors. It is the one that a C#
    /// compiler gives it.
    /// </summary>
    public string InMetadata(string part) => $"{FullInterface}.{part}";
}
