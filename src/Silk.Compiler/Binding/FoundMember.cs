using System.Diagnostics;
using Silk.Compiler.References;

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
