using System.Collections.Immutable;
using System.Diagnostics;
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
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members that have been reported, by their names. The checks that compare the members of a type with those that it
/// inherits work by name, so they stop by name: whether they would find an error once the member is corrected is not known.
/// </summary>
internal sealed partial class Binder
{
    // The names of the members of each type that have an error in their declarations, or that have been reported for what they
    // override, implement or hide. Of a member that is not supported, only the name is known. An error in a default
    // value does not count, because those are bound only with the bodies.
    private readonly HashSet<(DeclaredTypeSymbol Type, string Name)> _failedMembers = [];

    // The names of the members that each type has been reported for because it leaves them out, or because it inherits several
    // and must choose. What it declares once that is corrected is what 'super' means in its subtypes.
    private readonly HashSet<(DeclaredTypeSymbol Type, string Name)> _undecidedMembers = [];

    // The members used on 'super' so far, with where the errors about each use are, or null once '_undecidedMembers' is complete.
    // A body that is bound to infer a type can come before.
    private List<(NamedType Type, string Name, TextSpan Span)>? _earlyUsesOnSuper = [];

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
    /// That may have been reported somewhere else, such as at a type with a broken member.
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
    private void DeclareFailedMember(DeclaredTypeSymbol type, string name) => AddFailedMember(type, name, _types.MembersOf(type));

    private void AddFailedMember(DeclaredTypeSymbol type, string name, TypeScope members)
    {
        if (_failedMembers.Add((type, name)))
            members.AddValueCandidate(VariableSymbol.OfFailedDeclaration(name));
    }

    /// <summary>
    /// Gets the name of <paramref name="member"/>, without the interface before it if it implements one of that explicitly.
    /// </summary>
    internal static string NameOf(ValueSymbol member) => member.ExplicitName?.Member ?? member.Name;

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
        => _failedMembers.Count > 0 && _types.SelfAndSupertypesOf(type).Any(declaring => HasFailedMember(declaring, name));

    /// <summary>
    /// Gets whether <paramref name="type"/>, that of a value or before a dot, may have a failed member <paramref name="name"/>.
    /// On <c>super</c>, one of the code's own type counts too.
    /// </summary>
    private bool MayMeanFailedMember(NamedType type, string name)
        => InheritingTypeOf(type) is DeclaredTypeSymbol inheriting && MayMeanFailedMember(inheriting, name);

    /// <summary>
    /// Gets whether the member <paramref name="name"/> of <paramref name="type"/>, used at <paramref name="span"/>, may be a
    /// failed one, or on <c>super</c> one that a type above leaves out or must choose, so that nothing is reported about the use.
    /// Until that is known for every type, a use on <c>super</c> is also recorded (see <see cref="ForgetErrorsOfUndecidedMembers"/>).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="name">The name.</param>
    /// <param name="span">The name in the program, or the whole call, whose arguments are compared with the parameters.</param>
    private bool MayMeanFailedMember(NamedType type, string name, TextSpan span)
    {
        if (type.IsSuper)
            _earlyUsesOnSuper?.Add((type, name, span));
        return MayMeanFailedMember(type, name) || type.IsSuper && IsUndecidedOnSuper(type, name);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/>, that of <c>super</c>, or one of its supertypes has been reported for the member
    /// <paramref name="name"/> because it leaves it out or must choose one. The type that the code is in does not count.
    /// </summary>
    private bool IsUndecidedOnSuper(NamedType type, string name)
    {
        if (_undecidedMembers.Count == 0)
            return false;

        var above = type.PlainSuperOf is { } user ? _types.SelfAndSupertypesOf(user).Skip(1)
            : type.Type is DeclaredTypeSymbol listed ? _types.SelfAndSupertypesOf(listed)
            : [];
        return above.Any(inherited => _undecidedMembers.Contains((inherited, name)));
    }

    /// <summary>
    /// Takes back what has been reported about the uses on <c>super</c> that were bound before every type was checked, if they
    /// turn out to be undecided (see <see cref="IsUndecidedOnSuper"/>).
    /// </summary>
    private void ForgetErrorsOfUndecidedMembers()
    {
        DiagnosticBag[] reported = [_programDiagnostics, .. _bodies.Select(static body => body.Diagnostics)];
        foreach (var (_, _, span) in (_earlyUsesOnSuper ?? []).Where(use => IsUndecidedOnSuper(use.Type, use.Name)))
        {
            foreach (var diagnostics in reported)
                diagnostics.RemoveIn(span, count: 0);
        }

        _earlyUsesOnSuper = null;
    }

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
        if (IsUnchecked(type, NameOf(member)))
        {
            // What seems to override nothing may override a member that is not known.
            var isValid = _body.Try(check) is { Value: true, Diagnostics.HasErrors: false };
            return _overridesOfNothing.Remove(member) || isValid;
        }

        var reported = _diagnostics.Count;
        return check() && !_diagnostics.HasErrorsAfter(reported);
    }
}
