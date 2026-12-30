using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A member that a type has only through an interface.
/// </summary>
/// <param name="Member">The member of the interface.</param>
/// <param name="Interface">The interface that it is used through.</param>
/// <param name="ImplementedIn">The type that implements it, or the interface that gives it a body.</param>
internal sealed record MemberOfInterface(MemberSymbol Member, NamedTypeSymbol Interface, NamedTypeSymbol ImplementedIn)
{
    /// <summary>Gets the member that implements it explicitly, or <see langword="null"/> if that is one that no program can name.</summary>
    public MemberSymbol? Implementation { get; init; }

    /// <summary>Gets whether a .NET interface settles a conflict with another member like it by giving it a body.</summary>
    public bool IsSettled => Implementation is null && ImplementedIn.IsInterface;

    /// <summary>Gets the interface that gives it a body, or <see langword="null"/> if a class or struct implements it.</summary>
    public NamedTypeSymbol? DefaultIn => ImplementedIn.IsInterface ? ImplementedIn : null;

    /// <summary>Gets whether a class that is not from Silk implements it.</summary>
    public bool IsInDotNetClass => Implementation is null && !ImplementedIn.IsInterface;
}
