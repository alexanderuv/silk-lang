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
    /// Reports the properties and nested types of <paramref name="type"/> that would hide an inherited member.
    /// Its methods, and what its properties override, have been checked (see <see cref="CheckOverride"/> and
    /// <see cref="CheckPropertyOverride"/>).
    /// </summary>
    private void CheckHidingMembers(DeclaredTypeSymbol type)
    {
        foreach (var property in type.Properties)
        {
            if (property.IsOverride || _failedOverrides.Contains(property))
                continue;

            var hidesMember = IsNameReported(property.Name)
                ? FindMemberHiddenBy(type, property) is not null
                : ReportHidingMember(type, property, property.DeclaredAt);
            if (hidesMember)
                _failedOverrides.Add(property);
        }

        foreach (var nested in (type as ClassSymbol)?.NestedTypes.DistinctBy(static nested => nested.Name) ?? [])
        {
            if (!IsNameReported(nested.Name))
                ReportHidingMember(type, nested, nested.Declaration.Name.Span);
        }

        // It is that of the type, of a member that every type of the kind has, or of another member of the type.
        bool IsNameReported(string name)
            => name == type.Name || IsNameOfMethodOfAny(name) || IsNameOfCommonMember(name, type) || HasFailedMember(type, name) || type.Methods.Any(method => method.Name == name);
    }

    /// <summary>
    /// Reports that <paramref name="member"/>, a method, property or nested type of <paramref name="type"/> that is
    /// named at <paramref name="span"/>, would hide an inherited member. Which of the two a use of the name means is
    /// not known then, so the uses report nothing more.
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
                property.IsMutable ? "var" : "let");
        }
        else
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, notes, name, kind, owner);
        }

        DeclareNameWithError(type, name);
        return true;
    }

    /// <summary>
    /// Reports the members that hide an inherited one whose type had to be inferred to tell, once that is possible (see
    /// <see cref="IsApartInDotNet"/>).
    /// </summary>
    private void CheckMembersBesideInferred()
    {
        foreach (var (member, (type, span)) in _membersBesideInferred)
        {
            if (!ReportHidingMember(type, member, span) || member is not ValueSymbol value)
                continue;

            _failedOverrides.Add(value);
            // It is no longer an override of nothing.
            _overridesOfNothing.Remove(value);
        }
    }

    /// <summary>
    /// Finds the closest member that <paramref name="type"/> inherits and that <paramref name="member"/>, a method,
    /// property or nested type of it, would hide: one with the same name, except that a method hides only a
    /// method with the same parameter types, and that a nested type can have the name of another. A member that the
    /// type cannot use does not count (see <see cref="IsInherited(Visibility, DeclaredTypeSymbol, DeclaredTypeSymbol)"/>),
    /// and neither does a .NET one that a subclass in another assembly cannot use. A name that failed in a base class has
    /// been reported, and so has a property that should override the inherited one.
    /// </summary>
    /// <returns>
    /// The type that declares the member, the member itself if it is one of the program or a .NET property, its kind,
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
                if (HasFailedMember(declared, name))
                    continue;
                if (declared.FindProperty(name) is { } property && IsInherited(property, type))
                {
                    return member is PropertySymbol && CanBeOverridden(property)
                        ? null
                        : (declared, property, property.KindName, property.DeclaredAt);
                }

                if (declared.Methods.FirstOrDefault(method => method.Name == name && IsInherited(method, type) && Hides(method)) is { } hidden)
                    return hidden.MayBeAbstract ? null : (declared, hidden, Method, hidden.DeclaredAt);
                if (member is not TypeSymbol && _bodyScopes[declared].LookupLocalType(name) is DeclaredTypeSymbol nested && IsInherited(nested.Visibility, declared, type))
                    return (declared, nested, Type, nested.Declaration.Name.Span);
                continue;
            }

            foreach (var owner in declaring.Levels.SelectMany(static level => level))
            {
                if (owner.Methods.Concat(owner.ProtectedMethods).Any(method => IsNamed(method, name) && Hides(method) && IsInheritedIfLeftOut(declaring, method)))
                    return (owner.SilkType, null, Method, null);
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

        var ofInterface = InheritedFromInterfaces(type, name).FirstOrDefault(inherited => IsHiddenInInterface(inherited, member) && !IsHiddenInDotNet(type, inherited));
        return ofInterface is null ? null : (OwnerOf(ofInterface), ofInterface, ofInterface is FunctionSymbol ? Method : "property", DeclaredAtOf(ofInterface));

        bool Hides(FunctionSymbol inherited) => member is not FunctionSymbol method || HasParametersOf(inherited, method, type);
    }

    /// <summary>
    /// Gets whether <paramref name="member"/> of a type would hide <paramref name="inherited"/>, one of an interface with its
    /// name. An interface declares no nested types. A member of the kind of the inherited one implements it instead, or must be marked
    /// <c>override</c> to do so.
    /// </summary>
    private bool IsHiddenInInterface(ValueSymbol inherited, Symbol member)
        => !_failedOverrides.Contains(inherited) && (member is TypeSymbol || inherited is FunctionSymbol != member is FunctionSymbol);

    /// <summary>
    /// Gets whether <paramref name="type"/> can use a member of <paramref name="declaring"/>, one of its base classes,
    /// that has <paramref name="visibility"/>. Only a class nested in that one can use a <c>private</c> member
    /// (rule 4.5.2). Another class ignores it, and may have a member of the same name (rule 4.9.4).
    /// </summary>
    private bool IsInherited(Visibility visibility, DeclaredTypeSymbol declaring, DeclaredTypeSymbol type)
        => visibility != Visibility.Private || IsVisibleWithoutInheritance(visibility, declaring, _memberScopes[type]);

    /// <summary>
    /// Gets whether <paramref name="type"/> can use <paramref name="method"/>, one of a base class. A <c>private</c> one
    /// that is <c>open</c> or <c>abstract</c> has been reported, and which of the two is meant is not known.
    /// </summary>
    private bool IsInherited(MethodSymbol method, DeclaredTypeSymbol type)
        => IsInherited(method.Visibility, method.DeclaringType, type) && !(method.Visibility == Visibility.Private && (method.IsOpen || method.IsAbstract));

    /// <inheritdoc cref="IsInherited(MethodSymbol, DeclaredTypeSymbol)"/>
    /// <param name="property">The property.</param>
    /// <param name="type">The type that inherits it.</param>
    private bool IsInherited(PropertySymbol property, DeclaredTypeSymbol type)
        => IsInherited(property.Visibility, property.DeclaringType!, type)
            && !(property.Visibility == Visibility.Private && (property.IsOpen || property.IsAbstract));
}
