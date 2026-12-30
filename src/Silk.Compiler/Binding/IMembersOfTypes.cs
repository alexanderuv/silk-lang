using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// What <see cref="ProgramTypes"/> has to know about the members of types: a member hides the nested types of its name that the type
/// inherits, and one that the code cannot use says why its name means no type there.
/// </summary>
internal interface IMembersOfTypes
{
    /// <summary>
    /// Finds the innermost member <paramref name="name"/> of <paramref name="type"/>, a .NET type, that the code at
    /// <paramref name="site"/> can use. If there is none, it finds one that this code cannot use, preferably one that it could on another object.
    /// </summary>
    /// <remarks>
    /// An interface can have several from unrelated interfaces. A property then comes before a method, and a use through the type finds a
    /// static member before any other, as a use on a value finds one that is not static.
    /// </remarks>
    FoundMember? FindMember(NamedType type, string name, UseSite site);

    /// <summary>
    /// Gets whether <paramref name="type"/> itself declares a member <paramref name="name"/> that the code
    /// at <paramref name="site"/> can use, or one that failed. A .NET type also has those that it inherits.
    /// </summary>
    bool DeclaresMember(NamedType type, string name, UseSite site);

    /// <summary>
    /// Finds the member <paramref name="name"/> of <paramref name="type"/>, one of the program, its own or an inherited one, that the code
    /// at <paramref name="site"/> cannot use. Of several, it is the first that the code could use on another object, which says more than
    /// one that it cannot use at all, or else the innermost one.
    /// </summary>
    HiddenMember? FindHiddenMember(DeclaredTypeSymbol type, string name, UseSite site);
}
