using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A member of a .NET type that some code names.
/// </summary>
/// <param name="Declaring">The type that declares it.</param>
/// <param name="Member">What it is, or <see langword="null"/> for a method that can be used.</param>
/// <param name="IsUsable">Whether the code can use it, as far as its visibility is concerned.</param>
internal sealed record FoundMember(MetadataTypeSymbol Declaring, MetadataMember? Member, bool IsUsable)
{
    /// <summary>Gets the member, which cannot be used, for an error.</summary>
    public HiddenMember AsHidden()
        => new(Declaring.SilkType, Member?.Visibility ?? throw new UnreachableException("Only a method that can be used has no description."), Member: null);
}

/// <summary>
/// A member that some code cannot use.
/// </summary>
/// <param name="Declaring">The type that declares it.</param>
/// <param name="Visibility">Its visibility as Silk writes it.</param>
/// <param name="Member">The member itself, or <see langword="null"/> if it is one of .NET.</param>
internal sealed record HiddenMember(TypeSymbol Declaring, string Visibility, Symbol? Member);
