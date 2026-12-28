using System.Reflection.Metadata;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The methods that are named like the accessors of a property, such as <c>get_X</c>. .NET matches an interface member with a
/// method by its name and signature alone, but an accessor cannot implement a method, nor a method an accessor (rule 4.10.7).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Reports the interface members that <paramref name="type"/>, a class or struct, does not implement, but that .NET could
    /// match with a member of the other kind which the type declares or inherits (rule 4.10.7). Those of its base class have
    /// been reported there.
    /// </summary>
    private void CheckMembersOfOtherKind(DeclaredTypeSymbol type)
    {
        if (type.HasUnknownSupertypes)
            return;

        var baseClass = BaseClassOf(type);
        HashSet<ValueSymbol> reported = [];
        foreach (var inherited in type.AllInterfaces)
        {
            foreach (var member in PublicMembersOf(inherited))
            {
                if (FindMatchOfOtherKind(type, member) is not { } match)
                    continue;

                // One explicit implementation is for all that .NET cannot implement apart.
                var shared = FindSharedMembers(member, type);
                if (!shared.Any(reported.Contains) && !shared.Any(IsReportedInBaseClass))
                    ReportOtherKind(type, match.Slot, match.Found, member);
                reported.UnionWith(shared);
            }

            if (inherited is MetadataTypeSymbol dotNet)
                CheckUnnamedOfOtherKind(type, dotNet);
        }

        CheckInterfacesOfDotNetBase(type);

        bool IsReportedInBaseClass(ValueSymbol member)
            => baseClass is not null
                && (baseClass.IsOrImplements(member.ContainingType!) ? FindMatchOfOtherKind(baseClass, member) is not null : IsTakenOfOtherKind(baseClass, member));
    }

    /// <summary>
    /// Reports the methods and properties of <paramref name="type"/> that .NET would take for members of
    /// <paramref name="interface"/> which no program can name, such as an indexer.
    /// </summary>
    private void CheckUnnamedOfOtherKind(DeclaredTypeSymbol type, MetadataTypeSymbol @interface)
    {
        var baseClass = BaseClassOf(type);
        var dotNetBase = (type as ClassSymbol)?.DotNetBaseClass;
        foreach (var slot in SlotsOf(@interface))
        {
            // Where a .NET base class has one, it is reported with the others that would need a bridge (see 'CheckUnmatchedByDotNet').
            if (FindNamedMember(@interface, slot) is null
                && dotNetBase?.HasUnmatchedMethodFor(slot) is not true
                && FindRunningOfOtherKind(type, slot) is { EnclosingType: not null } found
                && (baseClass is null
                    || (baseClass.IsOrImplements(@interface) ? FindRunningOfOtherKind(baseClass, slot) : FindTakenOfOtherKind(baseClass, slot)) is not { EnclosingType: not null }))
            {
                ReportOtherKind(type, slot, found, member: null);
            }
        }
    }

    /// <summary>
    /// Gets the methods and accessors of <paramref name="interface"/> that the runtime matches with those of a class, whatever
    /// their visibility is. An override in an interface of a Silk assembly is none, because it is called through what it overrides.
    /// </summary>
    private static IEnumerable<MetadataMethod> SlotsOf(MetadataTypeSymbol @interface)
        => @interface.Methods.Concat(@interface.ProtectedMethods).Concat(@interface.InaccessibleMethods)
            .Where(static method => method is { IsVirtual: true, IsStatic: false, CalledThrough.IsEmpty: true });

    /// <summary>
    /// Finds the member of <paramref name="interface"/> that <paramref name="slot"/> is or belongs to, or returns
    /// <see langword="null"/> if no program can implement it.
    /// </summary>
    private static ValueSymbol? FindNamedMember(MetadataTypeSymbol @interface, MetadataMethod slot)
        => PublicMembersOf(@interface).FirstOrDefault(member => DeclarationObstacleOf(member) is null && IsOrHasAccessor(member, slot));

    /// <summary>
    /// Reports the members that <paramref name="type"/> declares and that .NET would take for those of the interfaces which only
    /// its .NET base class has. If the direct base class is <c>abstract</c>, the runtime looks again for each member that no
    /// class implements.
    /// </summary>
    private void CheckInterfacesOfDotNetBase(DeclaredTypeSymbol type)
    {
        HashSet<ValueSymbol> reported = [];
        foreach (var inherited in InterfacesOfDotNetBase(type).Except(type.AllInterfaces).Cast<MetadataTypeSymbol>())
        {
            foreach (var slot in SlotsOf(inherited))
            {
                // The runtime does not look again for one that it has found in a base class, which has been reported there.
                if (FindTakenOfOtherKind(type, slot) is not { } found || found.EnclosingType != type)
                    continue;

                // The class cannot list a hidden interface to implement the member explicitly. Otherwise, that is for all accessors.
                var member = inherited.IsPublicType ? FindNamedMember(inherited, slot) : null;
                if (member is null || reported.Add(member) && !(BaseClassOf(type) is { } baseClass && IsTakenOfOtherKind(baseClass, member)))
                    ReportOtherKind(type, slot, found, member);
            }
        }
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> has the interface of <paramref name="member"/> only from its .NET base class, and the
    /// runtime takes a member of the other kind for it (see <see cref="FindTakenOfOtherKind"/>), which is reported.
    /// </summary>
    private bool IsTakenOfOtherKind(DeclaredTypeSymbol type, ValueSymbol member)
        => InterfacesOfDotNetBase(type).Except(type.AllInterfaces).Contains(member.ContainingType)
            && MethodsOf(member).OfType<MetadataMethod>().Any(slot => FindTakenOfOtherKind(type, slot) is not null);

    /// <summary>
    /// Finds the member that the runtime takes for <paramref name="slot"/>, a method or accessor of an interface that
    /// <paramref name="type"/> has only from its .NET base class: the first virtual one, from the outermost class of the program
    /// in, that a class declares whose direct base class is <c>abstract</c>.
    /// </summary>
    /// <returns>
    /// The member, or <see langword="null"/> if there is none, if it is of the same kind as <paramref name="slot"/>, or if the
    /// .NET base class implements that, or one of its interfaces does explicitly. A bridge then keeps the explicit
    /// implementation (see <see cref="BridgesToDefaultsOfDotNetBase"/>). One that the base class has only because of a member
    /// which it leaves out changes nothing, so that the class is an error as in one program.
    /// </returns>
    private FunctionSymbol? FindTakenOfOtherKind(DeclaredTypeSymbol type, MetadataMethod slot)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } dotNetBase }
            || dotNetBase.Implements(slot)
            || dotNetBase.HasBodyFor(slot) && dotNetBase.FindMatchFor(slot) is not null
            || FindNamedMember(slot.DeclaringType, slot) is { } member && FindClosestOverrides(InterfacesOfDotNetBase(type), member).Exists(IsExplicit))
        {
            return null;
        }

        ClassSymbol? taking = null;
        for (var current = type as ClassSymbol; current is not null; current = BaseClassOf(current))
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
    /// Finds a method or accessor of <paramref name="member"/>, one of an interface that <paramref name="type"/> has, for which
    /// the type has only one of the other kind, with that one.
    /// </summary>
    /// <returns>
    /// The two, or <see langword="null"/> if there are none, if the type implements <paramref name="member"/> or keeps what its
    /// .NET base class has for it (see <see cref="IsKeptFromLibrary"/>), or if something has been reported about it.
    /// </returns>
    private (FunctionSymbol Slot, FunctionSymbol Found)? FindMatchOfOtherKind(DeclaredTypeSymbol type, ValueSymbol member)
    {
        // Those of an override in an interface are called through what it overrides.
        foreach (var slot in MethodsOf(member).Where(static slot => slot.CalledThrough.IsEmpty))
        {
            if (FindClosestOfOtherKind(type, slot) is { } found)
                return IsKeptFromLibrary(type, member) || IsImplementedByItsKind(type, member) || IsReported() ? null : (slot, found);
        }

        return null;

        bool IsReported()
            => DeclarationObstacleOf(member) is not null || IsInConflict(type, member) || MayMeanFailedMember(type, member.Name);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> has an implementation of <paramref name="member"/>, one of an interface, or a member
    /// that would be one if it fitted, which is reported apart.
    /// </summary>
    private bool IsImplementedByItsKind(DeclaredTypeSymbol type, ValueSymbol member)
        => FindExplicitImplementation(type, member) is not null
            || (IsImplementedByDotNet(type, member) ? !RunsOtherKind(type, member) || FindImplementation(type, member) is not null
                // The member does not have to fit one that a .NET interface gives a body.
                : FindSettlingInterface(type, member) is null && FindMemberLike(type, member) is not null);

    /// <summary>
    /// Gets whether <paramref name="type"/> leaves <paramref name="member"/>, one of an interface, to its .NET base class, which
    /// implements it and whose implementation the runtime finds.
    /// </summary>
    private bool IsLeftToDotNet(DeclaredTypeSymbol type, ValueSymbol member) => IsImplementedByDotNet(type, member) && !RunsOtherKind(type, member);

    /// <summary>
    /// Gets whether the runtime would take a method for an accessor of <paramref name="member"/>, one of an interface that
    /// <paramref name="type"/> has, or an accessor for the method that it is.
    /// </summary>
    private bool RunsOtherKind(DeclaredTypeSymbol type, ValueSymbol member) => MethodsOf(member).Any(slot => FindRunningOfOtherKind(type, slot) is not null);

    /// <summary>
    /// Finds the method that the runtime would take for <paramref name="slot"/>, a method or accessor of an interface that
    /// <paramref name="type"/> has, if only one of the two is an accessor.
    /// </summary>
    private FunctionSymbol? FindRunningOfOtherKind(DeclaredTypeSymbol type, FunctionSymbol slot)
    {
        if (FunctionsLike(type, slot).FirstOrDefault(static own => own.IsVirtual) is not { } running || IsAccessor(running) == IsAccessor(slot))
            return null;

        // A type of the program cannot have both, which has been reported.
        return running.EnclosingType is { } declaring && FunctionsNamed(declaring, slot.Name).Any(own => IsAccessor(own) == IsAccessor(slot) && HasRuntimeSignatureOf(own, slot))
            ? null
            : running;
    }

    /// <summary>
    /// Finds the closest function that <paramref name="type"/> declares or inherits and that .NET could match with
    /// <paramref name="slot"/>, a method or accessor of an interface, although only one of the two is an accessor. As in C#, it
    /// does not have to be virtual.
    /// </summary>
    private FunctionSymbol? FindClosestOfOtherKind(DeclaredTypeSymbol type, FunctionSymbol slot)
        => FunctionsLike(type, slot).FirstOrDefault(own => IsAccessor(own) != IsAccessor(slot));

    private static bool IsAccessor(FunctionSymbol function) => function is AccessorSymbol or MetadataMethod { IsSpecialName: true };

    /// <summary>
    /// Gets the public methods and accessors of <paramref name="type"/> and its base classes, the closest first, that have the
    /// .NET name and signature of <paramref name="slot"/>, a method or accessor of an interface.
    /// </summary>
    private IEnumerable<FunctionSymbol> FunctionsLike(DeclaredTypeSymbol type, FunctionSymbol slot)
    {
        for (var current = type; current is not null; current = BaseClassOf(current))
        {
            foreach (var own in FunctionsNamed(current, slot.Name).Where(own => own.Visibility == Visibility.Public && HasRuntimeSignatureOf(own, slot)))
                yield return own;
        }

        if (type is not ClassSymbol { DotNetBaseClass: { } dotNet })
            yield break;

        foreach (var own in dotNet.LookupLevels.Types.SelectMany(static level => level).SelectMany(static declaring => declaring.Methods))
        {
            if (own.Name == slot.Name && own is { IsStatic: false, IsLeftOut: false } && HasRuntimeSignatureOf(own, slot, dotNet))
                yield return own;
        }
    }

    /// <summary>
    /// Gets the methods and accessors that <paramref name="type"/> declares under <paramref name="name"/>, their name in .NET. The
    /// type of a property is inferred if it is needed.
    /// </summary>
    private static IEnumerable<FunctionSymbol> FunctionsNamed(DeclaredTypeSymbol type, string name)
    {
        foreach (var method in type.Methods.Where(method => method.Name == name))
            yield return method;

        if (name is not ['g' or 's', 'e', 't', '_', .. var ofProperty] || type.FindProperty(ofProperty) is not { } property)
            yield break;

        // The accessors need the type.
        _ = property.Type;
        if (name[0] == 'g')
            yield return property.Getter;
        else if (property is { IsSetterUnknown: false, Setter: { } setter })
            yield return setter;
    }

    /// <summary>
    /// Gets whether <paramref name="own"/>, a method or accessor of a class or struct, has the signature that .NET needs to match
    /// it with <paramref name="slot"/>, one of an interface with the same name. What may be null does not count there.
    /// </summary>
    /// <param name="own">The method or accessor.</param>
    /// <param name="slot">The one of the interface.</param>
    /// <param name="extended">
    /// The .NET class whose type arguments for its base classes are those of <paramref name="own"/>, if that is one of .NET.
    /// </param>
    private bool HasRuntimeSignatureOf(FunctionSymbol own, FunctionSymbol slot, MetadataTypeSymbol? extended = null)
    {
        switch (own, slot)
        {
            case (MetadataMethod ofClass, MetadataMethod ofInterface):
                return ofClass.HasSignatureOf(ofInterface, extended?.LookupLevels.TypeArgumentsOf(ofClass.DeclaringType) ?? []);
            case (MetadataMethod, _) or (_, MetadataMethod):
                return own is not MetadataMethod { IsInitOnly: true }
                    && slot is not MetadataMethod { IsInitOnly: true }
                    && HaveSameDotNetParameters(own, slot, extended)
                    && ReturnIdentityOf(own) is { } identity
                    && identity == ReturnIdentityOf(slot);
            default:
                return own.HasSameTypesAs(slot);
        }

        string? ReturnIdentityOf(FunctionSymbol function)
            => function is MetadataMethod dotNet ? dotNet.IdentifySignature(extended?.LookupLevels.TypeArgumentsOf(dotNet.DeclaringType) ?? []).ReturnType
                : function.ReturnType.DotNetType == TypeSymbol.Unit ? nameof(PrimitiveTypeCode.Void)
                : IdentityOf(function.ReturnType);
    }

    /// <summary>
    /// Reports that <paramref name="found"/>, a method or accessor of <paramref name="type"/>, cannot implement
    /// <paramref name="slot"/>, one of an interface: where the type declares it, or where the type lists the interface. Nothing
    /// is reported if the name of either <see cref="IsUnchecked"/>.
    /// </summary>
    /// <param name="type">The class or struct.</param>
    /// <param name="slot">The method or accessor of the interface.</param>
    /// <param name="found">The one of the other kind.</param>
    /// <param name="member">
    /// The interface member that <paramref name="slot"/> is or belongs to, or <see langword="null"/> if no program can implement it.
    /// </param>
    private void ReportOtherKind(DeclaredTypeSymbol type, FunctionSymbol slot, FunctionSymbol found, ValueSymbol? member)
    {
        var (own, ofInterface) = (MemberWith(found), MemberWith(slot));
        if (IsUnchecked(type, own.Name) || IsUnchecked(type, ofInterface.Name))
            return;

        var owner = TypeNames.Of(OwnerOf(own), OwnerOf(ofInterface)).First;
        var @interface = NameIn(slot.ContainingType!, _bodyScopes[type]);
        var isDeclaredHere = OwnerOf(own) == type;
        var advice = (member is null ? null : AdviceToImplementExplicitly(type, member, member is FunctionSymbol ? "it" : "the property"))
            // Under another name, a class that must have the member would only be reported because it has none.
            ?? (member is not null && IsAbstractIn(type, member) && type is not ClassSymbol { IsAbstract: true } ? null : $"give the {(IsAccessor(found) ? "property" : "method")} another name");
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.AccessorForMethod,
            isDeclaredHere && DeclaredAtOf(own) is { } declaredAt ? declaredAt : SpanOfListed(type, OwnerOf(ofInterface)),
            [.. isDeclaredHere ? [] : NotesAt(DeclaredAtOf(own), owner, own.Name), .. NotesAt(DeclaredAtOf(ofInterface), @interface, ofInterface.Name)],
            Describe(found, own, owner),
            Describe(slot, ofInterface, @interface),
            advice is null ? "" : $"; {advice}");

        static string Describe(FunctionSymbol function, ValueSymbol member, string owner) => member switch
        {
            ValueMemberSymbol property => $"{(function == property.SetMethod ? "setter" : "getter")} of '{owner}.{(property as MetadataValueMember)?.MemberName ?? property.Name}'",
            // One of an event.
            _ when IsAccessor(function) => $"accessor '{owner}.{function.Name}'",
            _ => $"method '{owner}.{function.Name}'",
        };
    }

    /// <summary>
    /// Gets the property that <paramref name="function"/> is an accessor of, or the function itself if it is none.
    /// </summary>
    private static ValueSymbol MemberWith(FunctionSymbol function) => function switch
    {
        AccessorSymbol accessor => accessor.Property,
        MetadataMethod { IsSpecialName: true } dotNet => (ValueSymbol?)dotNet.DeclaringType.FindPropertyWith(dotNet) ?? function,
        _ => function,
    };
}
