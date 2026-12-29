using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a type in the header of another turned out to be. Each case but <see cref="Supertype"/> is an error.
/// </summary>
/// <param name="Specifier">Where the header lists it.</param>
internal abstract record ListedType(DelegationSpecifier Specifier)
{
    /// <summary>
    /// An interface or, for a class, also a class of the program or a .NET class that can be extended. It can still be listed
    /// beside one that it does not go with.
    /// </summary>
    /// <param name="Specifier">Where the header lists it.</param>
    /// <param name="Types">The type itself, after those around it that are named before it.</param>
    public sealed record Supertype(DelegationSpecifier Specifier, ImmutableArray<NamedType> Types) : ListedType(Specifier)
    {
        /// <summary>Gets the type itself.</summary>
        public NamedTypeSymbol Type => (NamedTypeSymbol)Types[^1].Type;
    }

    /// <summary>One that would be a <see cref="Supertype"/> without the parentheses around it.</summary>
    /// <param name="Specifier">Where the header lists it.</param>
    /// <param name="Types">The type itself, after those around it that are named before it.</param>
    public sealed record InParentheses(DelegationSpecifier Specifier, ImmutableArray<NamedType> Types) : ListedType(Specifier);

    /// <summary>A name that leads to no type.</summary>
    /// <param name="Specifier">Where the header lists it.</param>
    /// <param name="Name">The name, without parentheses or <c>?</c> around it.</param>
    /// <param name="Lookup">What was found instead.</param>
    public sealed record NotFound(DelegationSpecifier Specifier, TypeSyntax Name, TypeNameLookup Lookup) : ListedType(Specifier);

    /// <summary>A name that could lead to a type only if the type with the header inherited it from itself.</summary>
    /// <param name="Specifier">Where the header lists it.</param>
    public sealed record LeadsBack(DelegationSpecifier Specifier) : ListedType(Specifier);

    /// <summary>A type that is written as something else than a name.</summary>
    /// <param name="Specifier">Where the header lists it.</param>
    public sealed record NoName(DelegationSpecifier Specifier) : ListedType(Specifier);

    /// <summary>A type with <c>?</c>.</summary>
    /// <param name="Specifier">Where the header lists it.</param>
    /// <param name="Syntax">The type with the innermost <c>?</c>.</param>
    /// <param name="Types">The type before the <c>?</c>, after those around it that are named before it.</param>
    public sealed record Nullable(DelegationSpecifier Specifier, NullableTypeSyntax Syntax, ImmutableArray<NamedType> Types) : ListedType(Specifier);

    /// <summary>A type that is no interface, in the header of a struct or interface.</summary>
    /// <param name="Specifier">Where the header lists it.</param>
    /// <param name="Type">The type.</param>
    public sealed record NoInterface(DelegationSpecifier Specifier, NamedType Type) : ListedType(Specifier);

    /// <summary>A type that no class can extend.</summary>
    /// <param name="Specifier">Where the header lists it.</param>
    /// <param name="Type">The type.</param>
    /// <param name="Reason">Why.</param>
    public sealed record NotExtendable(DelegationSpecifier Specifier, NamedType Type, ReasonNotToExtend Reason) : ListedType(Specifier);

    /// <summary>A .NET class with an abstract member that is not accessible, so that no subclass can implement it.</summary>
    /// <param name="Specifier">Where the header lists it.</param>
    /// <param name="Type">The class.</param>
    /// <param name="Member">The member.</param>
    public sealed record WithInaccessibleMember(DelegationSpecifier Specifier, NamedType Type, AbstractMember Member) : ListedType(Specifier);

    /// <summary>A .NET type that Silk does not support, or that needs one which is not referenced.</summary>
    /// <param name="Specifier">Where the header lists it.</param>
    /// <param name="Definition">The type.</param>
    public sealed record NotUsable(DelegationSpecifier Specifier, MetadataTypeSymbol Definition) : ListedType(Specifier);

    /// <summary>A type with a <c>by</c>.</summary>
    /// <param name="Specifier">Where the header lists it.</param>
    public sealed record Delegated(DelegationSpecifier Specifier) : ListedType(Specifier);

    /// <summary>A type with the call of its constructor, in the header of a struct.</summary>
    /// <param name="Specifier">Where the header lists it.</param>
    /// <param name="IsInterface">Whether the struct could list it without the call.</param>
    public sealed record Constructed(DelegationSpecifier Specifier, bool IsInterface) : ListedType(Specifier);
}
