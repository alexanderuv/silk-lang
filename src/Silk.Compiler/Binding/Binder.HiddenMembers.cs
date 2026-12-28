using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members of a type that would hide an inherited one, which is an error (rule 4.9.4).
/// </summary>
internal sealed partial class Binder
{
    // What the errors call a .NET event.
    private const string EventKindName = "event";
    // The members that hide an inherited one only if its type, which is inferred, is not that of what it overrides, with their
    // types and where they are named.
    private readonly OrderedDictionary<Symbol, (DeclaredTypeSymbol Type, TextSpan Span)> _membersBesideInferred = [];

    /// <summary>
    /// Reports the properties and nested types of <paramref name="type"/> that would hide an inherited member, and adds their
    /// names to <paramref name="failed"/>. Its methods, and what its properties override, have been checked (see
    /// <see cref="CheckOverride"/> and <see cref="CheckPropertyOverride"/>).
    /// </summary>
    private void CheckHidingMembers(DeclaredTypeSymbol type, HashSet<string> failed)
    {
        foreach (var property in type.Properties.Where(property => !property.IsOverride && !failed.Contains(property.Name)))
            Check(property, property.DeclaredAt);
        foreach (var nested in (type as ClassSymbol)?.NestedTypes.DistinctBy(static nested => nested.Name) ?? [])
            Check(nested, nested.Declaration.Name.Span);

        void Check(Symbol member, TextSpan span)
        {
            // A nested type with the name of the class or of a method of 'Any' has been reported.
            if (member.Name != type.Name
                && !IsNameOfMethodOfAny(member.Name)
                && (IsUnchecked(type, member.Name) ? FindMemberHiddenBy(type, member) is not null : ReportHidingMember(type, member, span)))
            {
                failed.Add(member.Name);
            }
        }
    }

    /// <summary>
    /// Reports that <paramref name="member"/>, a method, property or nested type of <paramref name="type"/> that is
    /// named at <paramref name="span"/>, would hide an inherited member. Which of the two a use of the name means is
    /// not known then, so the name has failed (see <see cref="DeclareFailedMember"/>).
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportHidingMember(DeclaredTypeSymbol type, Symbol member, TextSpan span)
    {
        if (FindMemberHiddenBy(type, member) is not var (declaring, hidden, kind, declaredAt))
        {
            if (!_areAllDeclared && InterfaceMembersOf(type, member.Name).Any(inherited => !IsTypeKnown(inherited) && IsHiddenInInterface(inherited, member) && IsApartInDotNet(type, inherited)))
                _membersBesideInferred.TryAdd(member, (type, span));
            return false;
        }

        if (hidden is FunctionSymbol inheritedMethod && member is MethodSymbol method && DifferOnlyInNull(inheritedMethod, method, type))
        {
            ReportOverloadOfInherited(method, inheritedMethod, type, span);
            return true;
        }

        var name = member.Name;
        var owner = TypeNames.Of(type, declaring).Second;
        var notes = NotesAt(declaredAt, owner, name);
        if (hidden is PropertySymbol or MetadataProperty && member is PropertySymbol { Declaration: null, TypeSyntax: { } parameterType } property)
        {
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.ConstructorPropertyHidesInherited,
                span,
                notes,
                name,
                owner,
                $"{TokenSpelling.InCode(name)}: {_source.GetText(parameterType.Span)}",
                ModifierAdvice.RemoveFromParameter(property));
        }
        else
        {
            // An 'override' is meant to implement the member itself.
            if (hidden is ValueSymbol { ContainingType.IsInterface: true } && !(member is ValueSymbol own && IsMarkedOverride(own)))
            {
                ValueSymbol[] all = [.. InheritedFromInterfaces(type, name).Where(inherited => IsHiddenInInterface(inherited, member))];
                notes = [.. notes, .. NotesOnExplicitMembers(type, all, all.Length + 1, span)];
            }

            _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, notes, name, kind, owner);
        }

        return true;
    }

    /// <summary>
    /// Reports that <paramref name="method"/>, named at <paramref name="span"/>, differs from <paramref name="inherited"/>, which
    /// its type <paramref name="type"/> inherits, only in whether reference types are nullable (rule 4.17.1). If one of the two is
    /// for an interface, the type can have both by implementing that one explicitly (rule 4.10.6), so a note says so.
    /// </summary>
    private void ReportOverloadOfInherited(MethodSymbol method, FunctionSymbol inherited, DeclaredTypeSymbol type, TextSpan span)
    {
        List<DiagnosticNote> notes =
        [
            inherited.DeclaredAt is { } declaredAt
                ? NoteAtPrevious(inherited, declaredAt)
                : new DiagnosticNote(span, $"The inherited one is '{SignatureWithNames(inherited, new TypeNames(TypesIn(inherited)))}'"),
        ];
        // The inherited method may implement one of another language itself (rule 4.10.3).
        var ofInterface = inherited.ContainingType is { IsInterface: true } ? inherited
            : method.Implemented.OrderBy(member => IsOfOtherLanguage(member) && IsOfOtherLanguage(inherited)).FirstOrDefault();
        // In an interface, an explicit implementation would be a default for a member that has none.
        if (ofInterface is not null
            && !(type is InterfaceSymbol && ofInterface.IsAbstract)
            && AdviceToImplementExplicitly(type, ofInterface, $"'{SignatureWithNames(ofInterface, new TypeNames(TypesIn(ofInterface)))}'") is { } advice)
        {
            notes.Add(new DiagnosticNote(span, $"To have both, {advice}"));
        }

        _diagnostics.Report(DiagnosticDescriptors.Binder.OverloadsDifferOnlyInNull, span, [.. notes], NameOf(inherited, new TypeNames(TypesIn(inherited))));
    }

    /// <summary>
    /// Reports the members that hide an inherited one whose type had to be inferred to tell, once that is possible (see
    /// <see cref="IsApartInDotNet"/>).
    /// </summary>
    private void CheckMembersBesideInferred()
    {
        foreach (var (member, (type, span)) in _membersBesideInferred)
        {
            // An override of nothing has failed for that only, and is no longer one if it hides the inherited member.
            var isOverrideOfNothing = member is ValueSymbol value && _overridesOfNothing.ContainsKey(value);
            if (!isOverrideOfNothing && IsUnchecked(type, member.Name) || !ReportHidingMember(type, member, span))
                continue;

            DeclareFailedMember(type, member.Name);
            if (isOverrideOfNothing)
                _overridesOfNothing.Remove((ValueSymbol)member);
        }
    }

    /// <summary>
    /// Finds the closest member that <paramref name="type"/> inherits and that <paramref name="member"/>, a method,
    /// property or nested type of it, would hide: one with the same name, except that a method hides only a
    /// method with the same parameter types, and that a nested type can have the name of another. What is nullable in the parameters
    /// does not count, because .NET cannot tell such methods apart (rule 4.17.1). A member that the
    /// type cannot use does not count (see <see cref="IsInherited(Visibility, DeclaredTypeSymbol, DeclaredTypeSymbol)"/>),
    /// and neither does a .NET one that a subclass in another assembly cannot use. A property that should override the
    /// inherited one has been reported.
    /// </summary>
    /// <returns>
    /// The type that declares the member, the member itself if it is a method or property, or a nested type of the program, its kind,
    /// and where the program declares it, or <see langword="null"/> if there is none.
    /// </returns>
    private (TypeSymbol Declaring, Symbol? Member, string Kind, TextSpan? DeclaredAt)? FindMemberHiddenBy(DeclaredTypeSymbol type, Symbol member)
    {
        const string Method = "method";
        const string Type = "type";
        var name = member.Name;
        foreach (var declaring in HierarchyOf(NamedTypeOf(type)).Skip(1))
        {
            if (declaring.Type is DeclaredTypeSymbol declared)
            {
                if (declared.FindProperty(name) is { } property && IsInherited(property, type))
                {
                    return member is PropertySymbol && CanBeOverridden(property)
                        ? null
                        : (declared, property, property.KindName, property.DeclaredAt);
                }

                if (declared.Methods.FirstOrDefault(method => method.Name == name && IsInherited(method, type) && Hides(method)) is { } hidden)
                    return (declared, hidden, Method, hidden.DeclaredAt);
                if (member is not TypeSymbol && _bodyScopes[declared].LookupLocalType(name) is DeclaredTypeSymbol nested && IsInherited(nested.Visibility, declared, type))
                    return (declared, nested, Type, nested.Declaration.Name.Span);
                continue;
            }

            foreach (var owner in declaring.Levels.SelectMany(static level => level))
            {
                if (owner.Methods.Concat(owner.ProtectedMethods).FirstOrDefault(method => IsNamed(method, name) && Hides(method) && IsInheritedIfLeftOut(declaring, method)) is { } hiddenInDotNet)
                    return (owner.SilkType, hiddenInDotNet, Method, null);
                if (owner.FindOtherMember(name) is not { Kind: not MetadataMemberKind.Method } other || !other.IsPublic && other.Visibility != Visibility.Protected.Keyword)
                    continue;

                switch (other.Kind)
                {
                    case MetadataMemberKind.Event:
                        return (owner.SilkType, null, EventKindName, null);
                    case MetadataMemberKind.PropertyOrField when owner.FindValueMember(name) is { } value && IsInheritedIfLeftOut(declaring, value):
                        return member is PropertySymbol && CanBeOverridden(value) ? null : (owner.SilkType, value, value.KindName, null);
                    case MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType when member is not TypeSymbol:
                        return (owner.SilkType, null, Type, null);
                }
            }
        }

        if (type.AllInterfaces.OfType<MetadataTypeSymbol>()
            .FirstOrDefault(inherited => inherited.FindOtherMember(name) is { Kind: MetadataMemberKind.Event, IsPublic: true }) is { } withEvent)
        {
            return (withEvent, null, EventKindName, null);
        }

        if (FindStaticHiddenBy(type, member) is { } @static)
            return (@static.ContainingType!, @static, @static is FunctionSymbol ? Method : ((ValueMemberSymbol)@static).KindName, null);

        if (type is InterfaceSymbol
            && InterfacesWith(type.AllInterfaces, name, _memberScopes[type]).FirstOrDefault(
                inherited => inherited.FindOtherMember(name) is { Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType }) is { } around)
        {
            return (around, null, Type, null);
        }

        List<ValueSymbol> ofInterfaces = [.. InheritedFromInterfaces(type, name).Where(inherited => !IsHiddenInDotNet(type, inherited))];
        var ofInterface = ofInterfaces.Find(inherited => IsHiddenInInterface(inherited, member)) ?? WithoutOverridden(ofInterfaces).Find(IsLikeButForNull);
        return ofInterface is null ? null : (OwnerOf(ofInterface), ofInterface, ofInterface is FunctionSymbol ? Method : "property", DeclaredAtOf(ofInterface));

        bool Hides(FunctionSymbol inherited)
            => member is not FunctionSymbol method || HaveSameDotNetParameters(inherited, method, (type as ClassSymbol)?.DotNetBaseClass);

        // A class or struct that lacks an implementation of an abstract one is reported for that.
        bool IsLikeButForNull(ValueSymbol inherited)
            => member is FunctionSymbol method
                && inherited is FunctionSymbol other
                && (type is InterfaceSymbol || !IsAbstractIn(type, other))
                && DifferOnlyInNull(other, method, type);
    }

    /// <summary>
    /// Gets whether .NET cannot tell <paramref name="inherited"/>, a method that <paramref name="type"/> inherits, from
    /// <paramref name="method"/>, one of that type with its name, although a reference type is nullable in only one of them.
    /// </summary>
    private bool DifferOnlyInNull(FunctionSymbol inherited, FunctionSymbol method, DeclaredTypeSymbol type)
        => HaveSameDotNetParameters(inherited, method, (type as ClassSymbol)?.DotNetBaseClass) && !HasParametersOf(inherited, method, type);

    /// <summary>
    /// Gets whether <paramref name="member"/> of a type would hide <paramref name="inherited"/>, one of an interface with its
    /// name. An interface declares no nested types. A member of the kind of the inherited one implements it instead, or must be marked
    /// <c>override</c> to do so.
    /// </summary>
    private bool IsHiddenInInterface(ValueSymbol inherited, Symbol member)
        => member is TypeSymbol || inherited is FunctionSymbol != member is FunctionSymbol;

    /// <summary>
    /// Gets whether <paramref name="type"/> can use a member of <paramref name="declaring"/>, one of its base classes,
    /// that has <paramref name="visibility"/>. Only a class nested in that one can use a <c>private</c> member
    /// (rule 4.5.2). Another class ignores it, and may have a member of the same name (rule 4.9.4).
    /// </summary>
    private bool IsInherited(Visibility visibility, DeclaredTypeSymbol declaring, DeclaredTypeSymbol type)
        => visibility != Visibility.Private || IsVisibleWithoutInheritance(visibility, declaring, _memberScopes[type]);

    /// <summary>
    /// Gets whether <paramref name="type"/> can use <paramref name="method"/>, one of a base class.
    /// </summary>
    private bool IsInherited(MethodSymbol method, DeclaredTypeSymbol type) => IsInherited(method.Visibility, method.DeclaringType, type);

    /// <inheritdoc cref="IsInherited(MethodSymbol, DeclaredTypeSymbol)"/>
    /// <param name="property">The property.</param>
    /// <param name="type">The type that inherits it.</param>
    private bool IsInherited(PropertySymbol property, DeclaredTypeSymbol type) => IsInherited(property.Visibility, property.DeclaringType!, type);
}
