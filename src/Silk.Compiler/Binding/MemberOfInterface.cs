using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A member that a type has only through an interface.
/// </summary>
/// <param name="Member">The member of the interface.</param>
/// <param name="Interface">The interface that it is used through.</param>
/// <param name="Owner">The type that implements it, in a message.</param>
/// <param name="Name">The member with the interface, in a message.</param>
/// <param name="InterfaceName">The interface, in a message.</param>
internal sealed record MemberOfInterface(ValueSymbol Member, NamedTypeSymbol Interface, string Owner, string Name, string InterfaceName)
{
    /// <summary>Gets the notes at what implements it.</summary>
    public ImmutableArray<DiagnosticNote> Notes { get; init; } = [];

    /// <summary>Gets the member that implements it explicitly, or <see langword="null"/> if that is one that no program can name.</summary>
    public ValueSymbol? Implementation { get; init; }

    /// <summary>Gets the interface that gives it a body, or <see langword="null"/> if a class or struct implements it.</summary>
    public NamedTypeSymbol? DefaultIn { get; init; }

    /// <summary>Gets whether a class that is not from Silk implements it.</summary>
    public bool IsInDotNetClass { get; init; }

    /// <summary>Gets whether that is a .NET interface whose body settles a conflict with another member like it.</summary>
    public bool IsSettled { get; init; }
}
