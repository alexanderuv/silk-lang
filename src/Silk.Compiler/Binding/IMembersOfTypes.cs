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
    /// <paramref name="site"/> can use, which may be a nested type, or, if there is none, the innermost one that it cannot use, which
    /// hides nothing. One that it could use on another object comes before the others. Without a <paramref name="site"/>, only the
    /// public members can be used. An interface can have a property and a method of the name from two others. It is the
    /// property then, because a call finds the method itself. Of a static member, or a nested type, and one that
    /// is not static, from two unrelated interfaces, it is the one that the use at <paramref name="site"/> can mean.
    /// </summary>
    FoundMember? FindMember(NamedType type, string name, UseSite? site = null);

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
