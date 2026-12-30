using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a type, or one that it inherits from, declares under a name that some code uses.
/// </summary>
/// <param name="Member">The member or nested type.</param>
/// <param name="IsUsable">Whether the code can use it, as far as its visibility is concerned.</param>
internal sealed record FoundMember(OwnMember Member, bool IsUsable)
{
    /// <summary>Gets whether this is a method that the code can use. A call then chooses among all of the name.</summary>
    public bool IsUsableMethod => IsUsable && Member.Kind == OwnMemberKind.Method;

    /// <summary>Gets the member, which cannot be used, for an error.</summary>
    public HiddenMember AsHidden() => new(Member.DeclaringType.SilkType, Member.VisibilityKeyword, Member.Symbol);
}
