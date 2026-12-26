using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members that have been reported, by their names. The checks that compare the members of a type with those that it
/// inherits work by name, so they stop by name: whether they would find an error once the member is corrected is not known.
/// </summary>
internal sealed partial class Binder
{
    // The names of the members of each type that have an error in their declarations, or that have been reported for what they
    // override, implement or hide. Of a member that is not supported or that the parser abandoned, only the name is known. An
    // error in a default value does not count, because those are bound only with the bodies.
    private readonly HashSet<(DeclaredTypeSymbol Type, string Name)> _failedMembers = [];

    /// <summary>
    /// Runs <paramref name="declare"/>, which declares the member <paramref name="name"/> of <paramref name="type"/>, and
    /// calls <see cref="DeclareFailedMember"/> if that reports an error.
    /// </summary>
    private void DeclareMember(DeclaredTypeSymbol type, Token name, Action declare)
    {
        var reported = _diagnostics.Count;
        declare();
        if (_diagnostics.HasErrorsAfter(reported))
            DeclareFailedMember(type, name.Value as string ?? "");
    }

    /// <summary>
    /// Calls <see cref="DeclareFailedMember"/> if <paramref name="member"/> has a parameter or a written type that is not known.
    /// That may have been reported somewhere else, such as at a type that the parser abandoned.
    /// </summary>
    private void DeclareIfTypeUnknown(ValueSymbol member)
    {
        if (DeclaringTypeOfMember(member) is { } type && (HasFailedParameterType(member) || !IsTypeInferred(member) && TypeOf(member) == TypeSymbol.Error))
            DeclareFailedMember(type, NameOf(member));
    }

    /// <summary>
    /// Declares that a member <paramref name="name"/> of <paramref name="type"/> has been reported, here or by the parser, so
    /// that the uses of the name report nothing more, and neither do the checks of the type and its subtypes (see
    /// <see cref="IsUnchecked"/>).
    /// </summary>
    private void DeclareFailedMember(DeclaredTypeSymbol type, string name)
    {
        if (_failedMembers.Add((type, name)))
            _memberScopes[type].AddValueCandidate(new VariableSymbol(name, TypeSymbol.Error, isMutable: true));
    }

    /// <summary>
    /// Gets the name of <paramref name="member"/>, without the interface before it if it implements one of that explicitly.
    /// </summary>
    private static string NameOf(ValueSymbol member) => ExplicitNameOf(member)?.Member ?? member.Name;

    /// <summary>
    /// Gets whether <paramref name="type"/> itself has a member <paramref name="name"/> that <see cref="DeclareFailedMember"/>
    /// declared. A use of the name may mean that one, whatever other members have it.
    /// </summary>
    private bool HasFailedMember(DeclaredTypeSymbol type, string name) => _failedMembers.Contains((type, name));

    /// <summary>
    /// Gets whether <paramref name="type"/> or one of its supertypes has a failed member <paramref name="name"/> (see
    /// <see cref="HasFailedMember"/>), so that what a use of the name on the type means is not known.
    /// </summary>
    private bool MayMeanFailedMember(DeclaredTypeSymbol type, string name)
        => _failedMembers.Count > 0 && SelfAndSupertypesOf(type).Any(declaring => HasFailedMember(declaring, name));

    /// <summary>
    /// Gets whether <paramref name="type"/>, that of a value or before a dot, may have a failed member <paramref name="name"/>.
    /// On <c>super</c>, one of the code's own type counts too.
    /// </summary>
    private bool MayMeanFailedMember(NamedType type, string name)
        => InheritingTypeOf(type) is DeclaredTypeSymbol inheriting && MayMeanFailedMember(inheriting, name);

    /// <summary>
    /// Gets whether nothing is reported about how the members <paramref name="name"/> of <paramref name="type"/> go with each
    /// other and with what the type inherits: one of them has failed, there or in a supertype, or the header of the type or of a
    /// supertype has an error, so that the type may inherit anything.
    /// </summary>
    private bool IsUnchecked(DeclaredTypeSymbol type, string name) => type.HasUnknownSupertypes || MayMeanFailedMember(type, name);

    /// <summary>
    /// Runs <paramref name="check"/>, which links <paramref name="member"/> of <paramref name="type"/> to what it overrides or
    /// implements and reports what is wrong with that. Where the name <see cref="IsUnchecked"/>, nothing is reported.
    /// </summary>
    /// <returns>Whether nothing is wrong. If something is, the caller calls <see cref="DeclareFailedMember"/>.</returns>
    private bool CheckAgainstInherited(DeclaredTypeSymbol type, ValueSymbol member, Func<bool> check)
    {
        var isUnchecked = IsUnchecked(type, NameOf(member));
        var diagnostics = _diagnostics;
        if (isUnchecked)
            _diagnostics = new DiagnosticBag();

        var reported = _diagnostics.Count;
        var isValid = check() && !_diagnostics.HasErrorsAfter(reported);
        _diagnostics = diagnostics;

        // What seems to override nothing may override a member that is not known.
        return isUnchecked && _overridesOfNothing.Remove(member) || isValid;
    }
}
