using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.InheritedMembers;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityRules;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The checks of interface members with a body and of the default values of interface methods: what a type cannot inherit together
/// because of them, and what .NET would not match with them.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Checks <paramref name="member"/>, one of the interface <paramref name="type"/>, against those of the interfaces that
    /// it extends which it overrides, and links it to them, or reports why it does not fit.
    /// </summary>
    /// <param name="member">The method or property.</param>
    /// <param name="overridden">What it overrides.</param>
    /// <param name="type">Its interface.</param>
    /// <returns>Whether nothing is reported.</returns>
    private bool BindOverrideInInterface(ValueSymbol member, ImmutableArray<ValueSymbol> overridden, InterfaceSymbol type)
    {
        // One without 'override', which is an error, is linked too, so that nothing more is reported about the two.
        var (isOverride, span, modifiers) = member is PropertySymbol property
            ? (property.IsOverride, property.DeclaredAt, property.Modifiers)
            : (((MethodSymbol)member).IsOverride, DeclarationOf((MethodSymbol)member).Name.Span, DeclarationOf((MethodSymbol)member).Modifiers);
        if (ReportUndeclarableDefault(member, overridden, span, type))
            return false;
        if (member is PropertySymbol overriding)
            overriding.Implement([.. overridden.Cast<ValueMemberSymbol>()]);
        else
            Implement((MethodSymbol)member, type, overridden, compared: null);

        if (!isOverride)
        {
            ReportMissingOverride(member, overridden[0], type);
            return false;
        }

        var hasDefaults = member is MethodSymbol method && ReportDefaultValues(DeclarationOf(method), overridden[0], type);
        if (member is MethodSymbol withDefaults)
            CheckDefaultValues(withDefaults);
        var hasRightVisibility = CheckOverrideVisibility(modifiers, overridden[0], Visibility.Public, type);
        return CheckTypeAgainst(overridden, member) && hasRightVisibility && !hasDefaults;
    }

    /// <summary>
    /// Makes <paramref name="method"/>, one of <paramref name="type"/>, an implementation or override of
    /// <paramref name="implemented"/>, methods of interfaces, and gives it their default values (see
    /// <see cref="DefaultsOf"/>).
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="type">Its type.</param>
    /// <param name="implemented">What it implements.</param>
    /// <param name="compared">The method of the base class that it overrides, or <see langword="null"/>.</param>
    private void Implement(MethodSymbol method, DeclaredTypeSymbol type, IEnumerable<ValueSymbol> implemented, FunctionSymbol? compared)
    {
        ImmutableArray<FunctionSymbol> methods = [.. implemented.Cast<FunctionSymbol>()];
        method.Implement(methods, [.. DefaultsOf(type, methods, compared).Distinct()]);
    }

    /// <summary>
    /// Finds the methods whose default values the member of <paramref name="type"/> that implements
    /// <paramref name="implemented"/> has from them, without those that a method of the .NET base class repeats which
    /// <paramref name="ofClass"/> has its default values from. That member is <paramref name="ofClass"/> or
    /// overrides it.
    /// </summary>
    private IEnumerable<FunctionSymbol> DefaultsOf(DeclaredTypeSymbol type, IEnumerable<FunctionSymbol> implemented, FunctionSymbol? ofClass)
    {
        ImmutableArray<MetadataMethod> ofDotNet = [.. ofClass?.DefaultsDeclarations.OfType<MetadataMethod>().Where(static method => !method.DeclaringType.IsInterface) ?? []];
        return implemented.SelectMany(static method => method.DefaultsDeclarations)
            .Where(declared => !ofDotNet.Any(method => RepeatsDefaultsOf(declared, method, type)));
    }

    /// <summary>
    /// Gets whether <paramref name="method"/>, one with default values that <paramref name="type"/> inherits from its .NET base
    /// class, stands for those of <paramref name="declared"/>, an interface method, too. One of a Silk class does if it has them
    /// from there. C# declares them in both places, so one of a C# class does if the class has the interface.
    /// </summary>
    private bool RepeatsDefaultsOf(FunctionSymbol declared, MetadataMethod method, DeclaredTypeSymbol type)
    {
        var first = FindFirstWithDefaults(method);
        if (first.DeclaringType.Assembly.IsSilk)
            return DefaultsRepeatedBy(first).Contains(declared);

        // A Silk class below the C# one can have the interface too, but does not repeat its default values.
        return MetadataTypeSymbol.FindOutsideSilk(type)?.HasSupertype(declared.ContainingType) is true;
    }

    /// <summary>
    /// Checks that at most one of the methods that <paramref name="method"/> overrides and implements declares default values,
    /// or reports two that do. Those that a base class or an interface also has together are reported there.
    /// </summary>
    private void CheckDefaultValues(MethodSymbol method)
    {
        if (method.DefaultsDeclarations.Take(2).ToArray() is not [var first, var second]
            || method.Overridden is { } overridden && overridden.DefaultsDeclarations.Skip(1).Any()
            || method.Implemented.Any(static implemented => implemented.DefaultsDeclarations.Skip(1).Any())
            || HasSeveralDefaultsInBaseClass(method.DeclaringType, method))
        {
            return;
        }

        ReportSeveralDefaults(method.DeclaringType, method.Name, first, second, DeclarationOf(method).Name.Span);
    }

    /// <summary>
    /// Finds the methods whose default values the member of <paramref name="type"/> that is like <paramref name="method"/>
    /// has: its own, and those of the interface methods that it implements there.
    /// </summary>
    /// <returns>The methods, or none if <paramref name="type"/> has no such member.</returns>
    private FunctionSymbol[] FindDefaultsTogether(DeclaredTypeSymbol type, FunctionSymbol method)
    {
        if (_inherited.FindMemberLike(type, method) is not FunctionSymbol member)
            return [];

        var ofInterfaces = DefaultsOf(type, _inherited.InterfaceMembersLike(method, type).OfType<FunctionSymbol>(), member);
        return [.. member.DefaultsDeclarations.Concat(ofInterfaces.Where(declared => !IsUnrelatedInDotNet(type, declared, member))).Distinct()];
    }

    /// <summary>
    /// Gets whether the member like <paramref name="method"/> that the base class of <paramref name="type"/> in the program has
    /// takes default values from several declarations, which has been reported there.
    /// </summary>
    private bool HasSeveralDefaultsInBaseClass(DeclaredTypeSymbol type, FunctionSymbol method)
        => type.BaseClass is { } baseClass && FindDefaultsTogether(baseClass, method).Length > 1;

    /// <summary>
    /// Finds the method that a message names as the one that declares the default values of <paramref name="method"/>, which
    /// <paramref name="type"/> has. In metadata, a method of a Silk class repeats those of what it overrides or implements, which
    /// is where they are declared. If that is in an interface that the type cannot use, the method stands for it.
    /// </summary>
    private FunctionSymbol FindDeclarationOfDefaults(DeclaredTypeSymbol type, FunctionSymbol method)
    {
        if (method is not MetadataMethod { DeclaringType.IsInterface: false } ofClass)
            return method;

        // The class of the method says what it implements. A class below may implement the same member with another one.
        var first = FindFirstWithDefaults(ofClass);
        return first.DeclaringType.Assembly.IsSilk
            ? DefaultsRepeatedBy(first).FirstOrDefault(declared => CanUseOwnerOf(type, declared), first)
            : first;
    }

    /// <summary>
    /// Finds the method that <paramref name="method"/>, one of a class of another assembly with default values, has them from:
    /// the first one with any among those that it overrides, or itself. A method of C# declares its own, whatever it overrides.
    /// </summary>
    private static MetadataMethod FindFirstWithDefaults(MetadataMethod method)
    {
        var first = method;
        foreach (var overridden in method.DeclaringType.WithOverridden(method).TakeWhile(static overridden => overridden.HasDefaults))
        {
            first = overridden;
            if (!first.DeclaringType.Assembly.IsSilk)
                break;
        }

        return first;
    }

    /// <summary>
    /// Gets the interface methods whose default values <paramref name="method"/> repeats in metadata because it implements them,
    /// or none if it declares its own. It is one of a Silk class that overrides none with default values.
    /// </summary>
    private IEnumerable<FunctionSymbol> DefaultsRepeatedBy(MetadataMethod method)
        => _inherited.InterfaceMembersLike(method, method.DeclaringType).OfType<FunctionSymbol>().SelectMany(static implemented => implemented.DefaultsDeclarations);

    /// <summary>
    /// Reports at <paramref name="span"/> that the member <paramref name="name"/> of <paramref name="type"/> has the default values
    /// of both <paramref name="first"/> and <paramref name="second"/>.
    /// </summary>
    private void ReportSeveralDefaults(DeclaredTypeSymbol type, string name, FunctionSymbol first, FunctionSymbol second, TextSpan span)
    {
        (first, second) = (FindDeclarationOfDefaults(type, first), FindDeclarationOfDefaults(type, second));
        var names = new TypeNames([OwnerOf(first), OwnerOf(second)]);
        var (one, other) = (names.Of(OwnerOf(first)), names.Of(OwnerOf(second)));
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.SeveralDefaultValues,
            span,
            [.. NotesAt(DeclaredAtOf(first), one, name), .. NotesAt(DeclaredAtOf(second), other, name)],
            name,
            $"{one}.{name}",
            $"{other}.{name}");
    }

    /// <summary>
    /// Infers the types that tell whether a member of a class or struct implements a method with default values which another
    /// type implements explicitly, or is unrelated to it. A call that is bound to infer another type then has the
    /// right default values, unless the types depend on one another (see <see cref="CheckAssumedDefaults"/>).
    /// </summary>
    private void InferMembersBesideExplicit()
    {
        foreach (var type in _types.InOrder.Where(static type => type is not InterfaceSymbol && !type.HasUnknownSupertypes))
        {
            foreach (var method in type.AllInterfaces.SelectMany(PublicMembersOf).Where(member => member is FunctionSymbol { HasDefaults: true } && HasExplicitMember(type, member.Name)))
            {
                // An override comes after what it overrides (see 'InferOverriddenTypes').
                foreach (var member in _inherited.MembersLike(type, method).Reverse().Concat(FindSharedMembers(method, type)))
                    _ = _inference.TypeOf(member);
            }
        }
    }

    /// <summary>
    /// Checks what every class and interface inherits from its interfaces, once every declaration is known, so that the
    /// types of members can be inferred. A type comes after those that it inherits from, which are not reported again.
    /// </summary>
    private void CheckInheritedDefaults()
    {
        HashSet<DeclaredTypeSymbol> seen = [];
        Stack<(DeclaredTypeSymbol Type, bool AreSupertypesChecked)> pending = new(_types.InOrder.Reverse().Select(static type => (type, false)));
        while (pending.TryPop(out var next))
        {
            var (type, areSupertypesChecked) = next;
            if (areSupertypesChecked)
            {
                if (!type.HasUnknownSupertypes)
                    CheckInheritedDefaults(type);
            }
            else if (seen.Add(type))
            {
                pending.Push((type, true));
                foreach (var listed in type.Interfaces.OfType<InterfaceSymbol>())
                    pending.Push((listed, false));
                if (type.BaseClass is { } baseClass)
                    pending.Push((baseClass, false));
            }
        }
    }

    /// <summary>
    /// Reports the members that <paramref name="type"/> inherits from several interfaces and must override, because one of
    /// them has a body, and the default values that an inherited or generated member would have from several
    /// declarations.
    /// </summary>
    private void CheckInheritedDefaults(DeclaredTypeSymbol type)
    {
        CheckInheritedExplicitMembers(type);
        CheckBodiesOfDotNet(type);
        CheckUnmatchedByDotNet(type);
        HashSet<ValueSymbol> ofBaseClass = [.. type.InterfacesOfBaseClass.SelectMany(PublicMembersOf)];

        // One that a base class or an interface implements explicitly conflicts with no other. If the type implements it again,
        // only the type of that member is wrong.
        var inherited = _inherited.WithoutOverridden(_inherited.InterfaceMembersOf(type)
                .Where(member => !_inherited.IsOnlyInInterface(type, member, includesOwn: false) && !_inherited.IsApartInDotNet(type, member, includesOwn: false)))
            .OrderByDescending(ofBaseClass.Contains)
            .ThenByDescending(member => type.HasDotNetInterface(member.ContainingType));
        foreach (var named in inherited.GroupBy(static member => member.Name).Where(named => !_unknownMembers.MayMeanFailed(type, named.Key)))
        {
            List<ValueSymbol> remaining = [.. named];
            while (remaining is [var first, ..])
            {
                var same = remaining.FindAll(other => MemberSignatures.AreSameMember(first, other));
                remaining.RemoveAll(same.Contains);

                // The members of the base class come first, so the last one is new if any is.
                if (ofBaseClass.Contains(same[^1]) || _unknownMembers.IsInConflict(type, first))
                    continue;

                CheckInheritedTogether(type, same);
                if (type is not InterfaceSymbol
                    && first is FunctionSymbol method
                    && _inherited.FindMemberLike(type, method) is FunctionSymbol member
                    && !type.Methods.Contains(member)
                    && FindDefaultsTogether(type, method) is [var one, var other, ..]
                    && !HasSeveralDefaultsInBaseClass(type, method))
                {
                    ReportSeveralDefaults(type, first.Name, one, other, SpanOfListed(type, OwnerOf(same[^1])));
                }
            }
        }
    }

    /// <summary>
    /// Reports the members of .NET interfaces that have a body and that a member of the .NET base class of
    /// <paramref name="type"/> implements, but for which the runtime would run the body, or a member of the base
    /// class that another hides, if Silk cannot declare the bridge to the right one.
    /// Those without a body have been reported (see <see cref="CheckRequiredDotNetMembers"/>), and so have those with several
    /// (see <see cref="CheckBodiesOfDotNet"/>) and those of the base class.
    /// </summary>
    private void CheckUnmatchedByDotNet(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } dotNetBase })
            return;

        foreach (var inherited in type.AllInterfaces.Except(type.InterfacesOfBaseClass).OfType<MetadataTypeSymbol>())
        {
            var unmatched = inherited.InterfaceSlots
                .Where(dotNetBase.HasUnmatchedMethodFor)
                .Where(method => !PublicMembersOf(inherited).Any(member => IsOrHasAccessor(member, method) && _unknownMembers.IsInConflict(type, member)))
                .Select(inherited.DescribeMemberOf)
                .Where(member => member is { Obstacle: not null } or { IsAccessible: false } && !_unknownMembers.IsInConflict(type, member))
                .DistinctBy(static member => member.Name);
            foreach (var member in unmatched)
                ReportUndeclarableMember(type, inherited, member.Name, member.Obstacle ?? "it is not accessible", SpanOfListed(type, inherited));
        }
    }

    /// <summary>
    /// Reports the members of .NET interfaces that <paramref name="type"/> must override, because several of its interfaces give
    /// them a body, at least one as a .NET interface does in a member that no program can name (see
    /// <see cref="OverridesInInterfacesOf"/>), also where no program can override them. Those that the base class
    /// inherits like this have been reported.
    /// </summary>
    private void CheckBodiesOfDotNet(DeclaredTypeSymbol type)
    {
        ImmutableArray<NamedTypeSymbol> ofBase = [.. type.InterfacesOfDotNetBase, .. type.InterfacesOfBaseClass];
        var overridden = ofBase.Union(type.AllInterfaces).OfType<MetadataTypeSymbol>()
            .SelectMany(inherited => UnnamedOverridesOf(type, inherited))
            .Select(static other => other.Overridden)
            .Distinct();
        foreach (var method in overridden)
        {
            // Those of the base class come first, so the last one is new if any is.
            var overrides = OverridesInInterfacesOf(type, method).OrderByDescending(other => ofBase.Contains(other.Interface)).ToList();
            if (overrides is not [var (first, _), .., var (second, _)]
                || overrides.TrueForAll(static other => other.IsAbstract)
                || !overrides.Exists(other => HasUnnamedOverrides(type, other.Interface)))
            {
                continue;
            }

            // Those that no program can name, such as an event, have accessors that are reported together.
            if (PublicMembersOf(method.DeclaringType).FirstOrDefault(member => IsOrHasAccessor(member, method)) is not { } member)
            {
                var unnamed = method.DeclaringType.DescribeMemberOf(method);
                if (!_inherited.IsImplementedByDotNet(type, unnamed, method)
                    && !_unknownMembers.IsInConflict(type, unnamed))
                {
                    _unknownMembers.AddConflict(type, unnamed);
                    ReportUndeclarableMember(type, unnamed.DeclaringType, unnamed.Name, unnamed.Obstacle ?? "it is not accessible", SpanOfListed(type, second));
                }

                continue;
            }

            if (_inherited.HasMemberInstead(type, member)
                || _unknownMembers.IsInConflict(type, member)
                || _inherited.IsKeptByDotNet(type, member)
                || _inherited.FindExplicitImplementation(type, member)?.ContainingType is { } implementing && (implementing == type || !implementing.IsInterface)
                || OnlyLacksOverride(type, member))
            {
                continue;
            }

            _unknownMembers.AddConflict(type, member);
            if (_unknownMembers.IsUnchecked(type, member.Name) || _inherited.IsReportedInBaseClass(type, member) || ReportUndeclarableDefault(member, [member], SpanOfListed(type, second), type))
                continue;

            var names = new TypeNames([type, first, second]);
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.SeveralDefaults, SpanOfListed(type, second), names.Of(type), member.Name, names.Of(first), names.Of(second), AdviceToChooseOne(type, member, member));
        }
    }

    /// <summary>
    /// Reports <paramref name="members"/>, which <paramref name="type"/> inherits from its interfaces and which have the same
    /// name and parameters, if it must override them, also where no program can, or cannot inherit them together.
    /// An interface may inherit those that no one member can override, and the uses of its members say which one is meant.
    /// </summary>
    private void CheckInheritedTogether(DeclaredTypeSymbol type, List<ValueSymbol> members)
    {
        if (members.Count < 2)
            return;

        // Without an inferred type, what no one member can implement in a class or struct has been reported (see
        // CheckInheritedInterfaceMembers).
        foreach (var (i, member) in members.Index())
        {
            if (members.Take(i).FirstOrDefault(other => !_inherited.CanHaveOneImplementation(other, member) && !AreOfDotNetBase(type, other, member)) is not { } other)
                continue;

            if (type is not InterfaceSymbol)
            {
                ReportConflict(type, other, member, SpanOfListed(type, OwnerOf(members[^1])));
                _unknownMembers.AddConflict(type, members[0]);
            }

            return;
        }

        // Each is checked, because the .NET base class can implement one for an interface of its own and not the others.
        var unimplemented = members.FindAll(member => !_inherited.HasMemberLike(type, member));
        if (unimplemented.Count < 2 || unimplemented.Find(member => !IsAbstractIn(type, member)) is not { } @default)
            return;

        // One that is named like an accessor is reported, or an accessor that is named like it.
        if (type is not InterfaceSymbol && unimplemented.Exists(member => _inherited.FindMatchOfOtherKind(type, member) is not null))
            return;

        var (first, second) = @default == unimplemented[0] ? (@default, unimplemented[1]) : (unimplemented[0], @default);
        if (!ReportUndeclarableDefault(first, unimplemented, SpanOfListed(type, OwnerOf(second)), type))
            ReportSeveralImplementations(type, first, first, second);
        _unknownMembers.AddConflict(type, members[0]);
    }

    /// <summary>
    /// Reports that <paramref name="type"/> inherits <paramref name="member"/>, one of an interface, with both
    /// <paramref name="first"/> and <paramref name="second"/>, which two of its interfaces declare, and must override it.
    /// </summary>
    private void ReportSeveralImplementations(DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol first, ValueSymbol second)
    {
        if (_unknownMembers.IsUnchecked(type, member.Name))
            return;

        var names = new TypeNames([type, OwnerOf(first), OwnerOf(second)]);
        var (one, other) = (names.Of(OwnerOf(first)), names.Of(OwnerOf(second)));
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.SeveralDefaults,
            SpanOfListed(type, OwnerOf(second)),
            [.. NotesAt(DeclaredAtOf(first), one, first.Name), .. NotesAt(DeclaredAtOf(second), other, second.Name)],
            names.Of(type),
            member.Name,
            one,
            other,
            AdviceToChooseOne(type, member, member == first ? second : member));
    }

    /// <summary>
    /// Gets what a message advises to do about <paramref name="member"/>, which <paramref name="type"/> has from several
    /// interfaces, together with <paramref name="other"/>, unless both are the same one. An interface cannot override one that another
    /// member hides, except explicitly, and neither can a type that has something unrelated with its name, or that would
    /// need one member with two types.
    /// </summary>
    /// <returns>The advice with what comes before it, or an empty string if the type cannot use the interface that it would name.</returns>
    private string AdviceToChooseOne(DeclaredTypeSymbol type, ValueSymbol member, ValueSymbol other)
    {
        var isTaken = _inherited.HasMemberLike(type, member)
            || (member is FunctionSymbol ? type.FindProperty(member.Name) is not null : type.Methods.Any(own => own.Name == member.Name))
            || _types.BodyOf(type).LookupLocalType(member.Name) is not null
            || _inherited.FindMemberHiddenBy(type, member) is not null
            || _inherited.InterfaceMembersLike(member, type).Any(inherited => _inherited.IsHiddenInDotNet(type, inherited) || !_inherited.CanHaveOneImplementation(inherited, member));
        if (!isTaken)
            return "; override it to choose one";

        // One that both override settles it. Otherwise, one without a body is still missing if the other is implemented.
        var declared = DeclaredFor(member).Intersect(DeclaredFor(other)).FirstOrDefault() ?? DeclaredFor(IsAbstractIn(type, other) ? other : member).First();
        return AdviceToImplementExplicitly(type, declared, "it") is { } advice ? $"; {advice}" : "";

        // An interface that only overrides a member does not declare it.
        static IEnumerable<ValueSymbol> DeclaredFor(ValueSymbol inherited) => ImplementedBy(inherited).Any() ? ImplementedBy(inherited).SelectMany(DeclaredFor) : [inherited];
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> declares a member that would implement <paramref name="member"/>, one of an
    /// interface, but is not marked <c>override</c>. That is reported, and says all that is left to do.
    /// </summary>
    private bool OnlyLacksOverride(DeclaredTypeSymbol type, ValueSymbol member)
        => _inherited.MembersLike(type, member).FirstOrDefault() is { } own && own.ContainingType == type && _inherited.LacksOverride(own, member);

    /// <summary>
    /// Gets where the header of <paramref name="type"/> lists <paramref name="inherited"/>, an interface, or one that extends
    /// it, or the name of the type if only its base class has it.
    /// </summary>
    private TextSpan SpanOfListed(DeclaredTypeSymbol type, TypeSymbol inherited)
        => type.Interfaces.LastOrDefault(listed => _core.IsSubtype(listed, inherited)) is { } listed
            ? _types.WhereListed(type, listed).Span
            : type.Declaration.Name.Span;
}
