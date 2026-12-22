namespace Silk.Compiler.Symbols;

/// <summary>
/// A member of a type that has a value: a property of a type the program declares, or, as a
/// <see cref="References.MetadataValueMember"/>, a .NET property, field or constant. There is one
/// instance per member, so members are told apart by identity.
/// </summary>
internal abstract class ValueMemberSymbol : ValueSymbol
{
    /// <summary>Gets the type of the member's value.</summary>
    public abstract TypeSymbol Type { get; }

    /// <summary>Gets whether the member is used without an instance.</summary>
    public abstract bool IsStatic { get; }

    /// <summary>Gets what the member is, as an error says it: a property, a field or a constant.</summary>
    public abstract string KindName { get; }
}
