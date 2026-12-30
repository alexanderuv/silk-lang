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
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityRules;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members of a type that would hide an inherited one, which is an error.
/// </summary>
internal sealed partial class Binder
{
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
                && !_core.IsNameOfMethodOfAny(member.Name)
                && (_unknownMembers.IsUnchecked(type, member.Name) ? _inherited.FindMemberHiddenBy(type, member) is not null : ReportHidingMember(type, member, span)))
            {
                failed.Add(member.Name);
            }
        }
    }

    /// <summary>
    /// Reports that <paramref name="member"/>, a method, property or nested type of <paramref name="type"/> that is
    /// named at <paramref name="span"/>, would hide an inherited member. Which of the two a use of the name means is
    /// not known then, so the name has failed (see <see cref="UnknownMembers.Add"/>).
    /// </summary>
    /// <returns>Whether that is so; otherwise nothing is reported.</returns>
    private bool ReportHidingMember(DeclaredTypeSymbol type, Symbol member, TextSpan span)
    {
        if (_inherited.FindMemberHiddenBy(type, member) is not var (declaring, hidden, kind))
        {
            if (!_inference.CanInfer && _inherited.InterfaceMembersOf(type, member.Name).Any(inherited => !IsTypeKnown(inherited) && _inherited.IsHiddenInInterface(inherited, member) && _inherited.IsApartInDotNet(type, inherited)))
                _membersBesideInferred.TryAdd(member, (type, span));
            return false;
        }

        if (hidden is FunctionSymbol inheritedMethod && member is MethodSymbol method && MemberSignatures.DifferOnlyInNull(inheritedMethod, method, LookupLevels.Of(type)))
        {
            ReportOverloadOfInherited(method, inheritedMethod, type, span);
            return true;
        }

        var name = member.Name;
        var owner = TypeNames.Of(type, declaring).Second;
        var notes = NotesAt(DeclaredAtOf(hidden), owner, name);
        if (hidden is ValueMemberSymbol and not IFieldSymbol && member is PropertySymbol { Declaration: null, TypeSyntax: { } parameterType } property)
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
                ValueSymbol[] all = [.. _inherited.InheritedFromInterfaces(type, name).Where(inherited => _inherited.IsHiddenInInterface(inherited, member))];
                notes = [.. notes, .. NotesOnExplicitMembers(type, all, all.Length + 1, span)];
            }

            _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, span, notes, name, kind, owner);
        }

        return true;
    }

    /// <summary>
    /// Reports that <paramref name="method"/>, named at <paramref name="span"/>, differs from <paramref name="inherited"/>, which
    /// its type <paramref name="type"/> inherits, only in whether reference types are nullable. If one of the two is
    /// for an interface, the type can have both by implementing that one explicitly, so a note says so.
    /// </summary>
    private void ReportOverloadOfInherited(MethodSymbol method, FunctionSymbol inherited, DeclaredTypeSymbol type, TextSpan span)
    {
        List<DiagnosticNote> notes =
        [
            inherited.DeclaredAt is { } declaredAt
                ? NoteAtPrevious(inherited, declaredAt)
                : new DiagnosticNote(span, $"The inherited one is '{SignatureWithNames(inherited, new TypeNames(TypesIn(inherited)))}'"),
        ];
        // The inherited method may implement one of another language itself.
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
    /// <see cref="InheritedMembers.IsApartInDotNet"/>).
    /// </summary>
    private void CheckMembersBesideInferred()
    {
        foreach (var (member, (type, span)) in _membersBesideInferred)
        {
            // An override of nothing has failed for that only, and is no longer one if it hides the inherited member.
            var isOverrideOfNothing = member is ValueSymbol value && _overridesOfNothing.ContainsKey(value);
            if (!isOverrideOfNothing && _unknownMembers.IsUnchecked(type, member.Name) || !ReportHidingMember(type, member, span))
                continue;

            _unknownMembers.Add(type, member.Name);
            if (isOverrideOfNothing)
                _overridesOfNothing.Remove((ValueSymbol)member);
        }
    }
}
