using System.Collections.Immutable;

namespace Silk.Compiler.Symbols;

/// <summary>
/// A property, field or constant. There is one instance for each member, so members are told apart by identity.
/// </summary>
internal abstract class ValueMemberSymbol : MemberSymbol
{
    /// <summary>
    /// Gets the type of the values that can be assigned to the member. It is <see cref="Type"/>, except that an
    /// attribute of a .NET member can say that only one of the two may be null.
    /// </summary>
    public virtual TypeSymbol AssignedType => Type;

    /// <summary>Gets what the member is in messages, such as <c>field</c>.</summary>
    public abstract string KindName { get; }

    /// <summary>Gets where the member can be assigned if it <see cref="MemberSymbol.HasSetter"/>.</summary>
    public virtual Visibility SetterVisibility => Visibility;

    /// <summary>
    /// Gets the visibility of the setter as Silk writes it, also of a .NET one that no program can use.
    /// </summary>
    public virtual string? SetterKeyword => HasSetter ? SetterVisibility.Keyword : null;

    /// <summary>Gets whether the member has a setter that only the code that creates an object can use.</summary>
    public virtual bool IsInitOnly => false;

    /// <summary>
    /// Gets why no code can assign the member, as an error says it after the name, or <see langword="null"/> if some
    /// can.
    /// </summary>
    public virtual string? ReasonNotToAssign => null;

    /// <summary>Gets the <see cref="ReasonNotToAssign"/> of a property.</summary>
    protected string? ReasonWithoutSetter => SetterKeyword is null ? "has no setter" : null;

    public override ValueMemberSymbol? Overridden => null;

    public override IReadOnlyList<ValueMemberSymbol> Implemented => [];
}
