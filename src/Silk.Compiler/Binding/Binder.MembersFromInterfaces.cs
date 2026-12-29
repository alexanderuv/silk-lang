using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The answers about the members that types have from interfaces, as far as the lookup of members needs them.
/// </summary>
internal sealed partial class Binder
{
    /// <inheritdoc/>
    NamedTypeSymbol? IMembersFromInterfaces.FindInterfaceWith(NamedType type, string name, UseSite site)
        => type.InheritingType is { } inheriting ? FindInterfaceWith(inheriting, name, type.IsSuper, site) : null;

    /// <inheritdoc/>
    ImmutableArray<FunctionSymbol> IMembersFromInterfaces.MethodsOf(NamedType type, string name, ImmutableArray<FunctionSymbol> leftOut, UseSite site)
    {
        var methods = type.InheritingType is { } inheriting ? InterfaceMethodsOf(inheriting, name, type.IsSuper, site) : [];
        // An abstract method that a library class has for interfaces which the code cannot use can say more than the others.
        if (!site.IsThroughType)
            methods = [.. methods.Where(method => !leftOut.Any(other => MemberSignatures.AreSameMember(method, other) && !SaysAtLeast(method, other)))];
        return [.. methods, .. leftOut.Where(method => !methods.Any(other => MemberSignatures.AreSameMember(method, other)))];
    }

    /// <inheritdoc/>
    IEnumerable<ValueSymbol> IMembersFromInterfaces.LeftOutMembersOf(NamedType type, string name, bool isThroughType, Func<ValueSymbol, bool>? isOverridden)
        => isThroughType ? AllLeftOutMembersOf(type, name) : LeftOutMembersOf(type, name, isOverridden);

    /// <inheritdoc/>
    bool IMembersFromInterfaces.IsReplaced(MetadataTypeSymbol type, ValueSymbol member)
        => member is ValueMemberSymbol value ? IsReplacedInInterfaces(type, value) || IsHiddenInDotNet(type, value) : IsOnlyInInterfaceOfLibrary(type, member);

    /// <inheritdoc/>
    MemberLookup IMembersFromInterfaces.UnlessAmbiguous(NamedType type, ValueMemberSymbol member, UseSite site)
        => type.IsSuper ? UnlessAmbiguousOnSuper(type, member, site)
            : type.InheritingType is { } inheriting ? UnlessAmbiguous(inheriting, member, site)
            : type.Definition is { IsInterface: true } library ? UnlessAmbiguousInLibrary(library, member)
            : new MemberLookup.Found(member);

    /// <inheritdoc/>
    MemberLookup? IMembersFromInterfaces.LookUpExplicit(NamedType type, string name, bool isCall, UseSite site)
        => (type.Definition is { } library ? LookUpExplicitInLibrary(library, name, isCall) : null)
            ?? (type.InheritingType is { } inheriting ? LookUpExplicitMember(inheriting, name, type.IsSuper, isCall, site) : null);
}
