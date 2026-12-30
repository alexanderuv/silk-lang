using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The methods that are named like the accessors of a property, such as <c>get_X</c>. .NET matches an interface member with a
/// method by its name and signature alone, but an accessor cannot implement a method, nor a method an accessor.
/// </summary>
internal sealed partial class InheritedMembers
{
    /// <summary>
    /// Finds the method that .NET takes for an accessor, or the reverse, in an interface that <paramref name="type"/> has only from its
    /// .NET base class. There is none if the base class or a default implements <paramref name="slot"/>.
    /// </summary>
    private FunctionSymbol? FindTakenOfOtherKind(DeclaredTypeSymbol type, MetadataMethod slot)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } dotNetBase }
            || !type.InterfacesOfDotNetBase.Contains(slot.DeclaringType)
            || dotNetBase.Implements(slot)
            || dotNetBase.HasBodyFor(slot) && dotNetBase.FindMatchFor(slot) is not null
            || slot.DeclaringType.FindNamedMember(slot) is { } member && FindClosestOverrides(type.InterfacesOfDotNetBase, member).Exists(static own => own.IsExplicit))
        {
            return null;
        }

        ClassSymbol? taking = null;
        foreach (var current in type.ProgramClasses.OfType<ClassSymbol>())
        {
            if (current.HasAbstractBaseClass
                && FunctionsLike(current, slot).FirstOrDefault(static own => own.IsVirtual)?.EnclosingType == current)
            {
                taking = current;
            }
        }

        return taking is null ? null : FindRunningOfOtherKind(taking, slot);
    }

    /// <summary>
    /// Finds a method or accessor of <paramref name="member"/>, one of an interface that <paramref name="type"/> or only its .NET
    /// base class has, for which the type has only one of the other kind, with that one.
    /// </summary>
    /// <returns>
    /// The two, or <see langword="null"/> if there are none, or if the member is implemented or has been reported otherwise.
    /// </returns>
    public (FunctionSymbol Slot, FunctionSymbol Found)? FindMatchOfOtherKind(DeclaredTypeSymbol type, MemberSymbol member)
    {
        if (!type.AllInterfaces.Contains(member.ContainingType))
        {
            return member.DeclarationObstacle is not null ? null : member.Methods.OfType<MetadataMethod>().Select(slot => (slot, Found: FindTakenOfOtherKind(type, slot)))
                .Where(static match => match.Found is not null)
                .Select(static match => ((FunctionSymbol, FunctionSymbol)?)(match.slot, match.Found!))
                .FirstOrDefault();
        }

        // Those of an override in an interface are called through what it overrides.
        foreach (var slot in member.Methods.Where(static slot => slot.CalledThrough.IsEmpty))
        {
            if (FindClosestOfOtherKind(type, slot) is { } found)
                return IsKeptFromLibrary(type, member) || IsImplementedByItsKind(type, member) || IsReported() ? null : (slot, found);
        }

        return null;

        bool IsReported()
            => member.DeclarationObstacle is not null || unknown.IsInConflict(type, member) || unknown.MayMeanFailed(type, member.Name);
    }

    /// <summary>
    /// Finds the member of the program that .NET takes for <paramref name="slot"/> although only one of the two is an accessor. No
    /// program can name the slot, such as one of an indexer, so nothing else can implement it.
    /// </summary>
    public FunctionSymbol? FindUnnamedOfOtherKind(DeclaredTypeSymbol type, MetadataMethod slot)
    {
        var found = !type.AllInterfaces.Contains(slot.DeclaringType) ? FindTakenOfOtherKind(type, slot)
            // Where a .NET base class has one, it is reported with the others that would need a bridge (see 'CheckUnmatchedByDotNet').
            : type is ClassSymbol { DotNetBaseClass: { } dotNetBase } && dotNetBase.HasUnmatchedMethodFor(slot) ? null
            : FindRunningOfOtherKind(type, slot);
        return found is { EnclosingType: not null } ? found : null;
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> has an implementation of <paramref name="member"/>, one of an interface, or a member
    /// that would be one if it fitted, which is reported apart.
    /// </summary>
    private bool IsImplementedByItsKind(DeclaredTypeSymbol type, MemberSymbol member)
        => FindExplicitImplementation(type, member) is not null
            || (IsImplementedByDotNet(type, member) ? !RunsOtherKind(type, member) || FindImplementation(type, member) is not null
                // The member does not have to fit one that a .NET interface gives a body.
                : FindSettlingInterface(type, member) is null && FindMemberLike(type, member) is not null);

    /// <summary>
    /// Gets whether <paramref name="type"/> leaves <paramref name="member"/>, one of an interface, to its .NET base class, which
    /// implements it and whose implementation the runtime finds.
    /// </summary>
    public bool IsLeftToDotNet(DeclaredTypeSymbol type, MemberSymbol member) => IsImplementedByDotNet(type, member) && !RunsOtherKind(type, member);

    /// <summary>
    /// Gets whether the runtime would take a method for an accessor of <paramref name="member"/>, one of an interface that
    /// <paramref name="type"/> has, or an accessor for the method that it is.
    /// </summary>
    private bool RunsOtherKind(DeclaredTypeSymbol type, MemberSymbol member) => member.Methods.Any(slot => FindRunningOfOtherKind(type, slot) is not null);

    /// <summary>
    /// Finds the method that the runtime would take for <paramref name="slot"/>, a method or accessor of an interface that
    /// <paramref name="type"/> has, if only one of the two is an accessor.
    /// </summary>
    public FunctionSymbol? FindRunningOfOtherKind(DeclaredTypeSymbol type, FunctionSymbol slot)
    {
        if (FunctionsLike(type, slot).FirstOrDefault(static own => own.IsVirtual) is not { } running || running.IsSpecialName == slot.IsSpecialName)
            return null;

        // A type of the program cannot have both, which has been reported.
        return running.EnclosingType is { } declaring && FunctionsNamed(declaring, slot.Name).Any(own => own.IsSpecialName == slot.IsSpecialName && MemberSignatures.HaveSameSlot(own, slot))
            ? null
            : running;
    }

    /// <summary>
    /// Finds the closest function that <paramref name="type"/> declares or inherits and that .NET could match with
    /// <paramref name="slot"/>, a method or accessor of an interface, although only one of the two is an accessor. As in C#, it
    /// does not have to be virtual.
    /// </summary>
    private FunctionSymbol? FindClosestOfOtherKind(DeclaredTypeSymbol type, FunctionSymbol slot)
        => FunctionsLike(type, slot).FirstOrDefault(own => own.IsSpecialName != slot.IsSpecialName);

    /// <summary>
    /// Gets the public methods and accessors of <paramref name="type"/> and its base classes, the closest first, that have the
    /// .NET name and signature of <paramref name="slot"/>, a method or accessor of an interface.
    /// </summary>
    public IEnumerable<FunctionSymbol> FunctionsLike(DeclaredTypeSymbol type, FunctionSymbol slot)
    {
        foreach (var current in type.ProgramClasses)
        {
            foreach (var own in FunctionsNamed(current, slot.Name).Where(own => own.Visibility == Visibility.Public && MemberSignatures.HaveSameSlot(own, slot)))
                yield return own;
        }

        if (type is not ClassSymbol { DotNetBaseClass: { } dotNet })
            yield break;

        foreach (var own in dotNet.LookupLevels.Types.SelectMany(static level => level).SelectMany(static declaring => declaring.Methods))
        {
            if (own is { IsStatic: false, IsLeftOut: false } && MemberSignatures.HaveSameSlot(own, slot, dotNet.LookupLevels))
                yield return own;
        }
    }

    /// <summary>
    /// Gets the methods and accessors that <paramref name="type"/> declares under <paramref name="name"/>, their name in .NET. The
    /// type of a property is inferred if it is needed.
    /// </summary>
    public IEnumerable<FunctionSymbol> FunctionsNamed(DeclaredTypeSymbol type, string name)
    {
        foreach (var method in type.Methods.Where(method => method.Name == name))
            yield return method;

        if (name is not ['g' or 's', 'e', 't', '_', .. var ofProperty] || type.FindProperty(ofProperty) is not { } property)
            yield break;

        // The accessors need the type.
        _ = memberTypes.TypeOf(property);
        if (name[0] == 'g')
            yield return property.Getter;
        else if (property.Setter is { } setter)
            yield return setter;
    }
}
