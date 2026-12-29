using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// What <see cref="MembersOfTypes"/> has to know about the members that types have from their interfaces: which of them a use means, where
/// several interfaces have the name, or a type implements the member explicitly or leaves it out.
/// </summary>
internal interface IMembersFromInterfaces
{
    /// <summary>
    /// Finds which of the interfaces of <paramref name="type"/> has the member <paramref name="name"/> that the code at
    /// <paramref name="site"/> means, for a type that has none of that name itself or from its base classes. Where one has a method and
    /// another a property, it is the property.
    /// </summary>
    NamedTypeSymbol? FindInterfaceWith(NamedType type, string name, UseSite site);

    /// <summary>
    /// Gets the methods <paramref name="name"/> that <paramref name="type"/> has from its interfaces, as far as the code at
    /// <paramref name="site"/> can mean them, together with <paramref name="leftOut"/>, those that its .NET base class leaves out.
    /// </summary>
    ImmutableArray<FunctionSymbol> MethodsOf(NamedType type, string name, ImmutableArray<FunctionSymbol> leftOut, UseSite site);

    /// <summary>
    /// Gets the members <paramref name="name"/> of interfaces that <paramref name="type"/>, a .NET class, leaves out and that are used
    /// through it, or that a class of the program inherits from it. A use through the type itself means none of them, so if
    /// <paramref name="isThroughType"/>, they are all there, and no type is needed to find out which are used.
    /// </summary>
    /// <param name="type">The .NET class.</param>
    /// <param name="name">The name.</param>
    /// <param name="isThroughType">Whether they are used through the type itself.</param>
    /// <param name="isOverridden">Gets whether the class of the program overrides a member, which is then not used, and whose type is not needed.</param>
    IEnumerable<ValueSymbol> LeftOutMembersOf(NamedType type, string name, bool isThroughType, Func<ValueSymbol, bool>? isOverridden = null);

    /// <summary>
    /// Gets whether a use of <paramref name="member"/> on a value of <paramref name="type"/>, if that is an interface of another assembly,
    /// does not mean it, because another one of its interfaces has a member instead or implements it explicitly.
    /// </summary>
    bool IsReplaced(MetadataTypeSymbol type, ValueSymbol member);

    /// <summary>
    /// Finds <paramref name="member"/>, a property, field or constant used on a value of <paramref name="type"/>, unless the code at
    /// <paramref name="site"/> can also mean one of another interface.
    /// </summary>
    MemberLookup UnlessAmbiguous(NamedType type, ValueMemberSymbol member, UseSite site);

    /// <summary>
    /// Looks up a member <paramref name="name"/>, used at <paramref name="site"/> on a value of <paramref name="type"/>, that the type has
    /// only through an interface, or through several, because it is implemented explicitly. If <paramref name="isCall"/>, a method is meant
    /// before a property.
    /// </summary>
    /// <returns>Which interfaces have it, or that it is not known, or <see langword="null"/> if there is no such member.</returns>
    MemberLookup? LookUpExplicit(NamedType type, string name, bool isCall, UseSite site);
}
