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
/// The declarations and checks of members that fail, so that the uses of the names report nothing more (see <see cref="UnknownMembers"/>).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Runs <paramref name="declare"/>, which declares the member <paramref name="name"/> of <paramref name="type"/>, and
    /// calls <see cref="UnknownMembers.Add"/> if that reports an error.
    /// </summary>
    private void DeclareMember(DeclaredTypeSymbol type, Token name, Action declare)
    {
        var reported = _diagnostics.Count;
        declare();
        if (_diagnostics.HasErrorsAfter(reported))
            _unknownMembers.Add(type, name.Value as string ?? "");
    }

    /// <summary>
    /// Calls <see cref="UnknownMembers.Add"/> if <paramref name="member"/> has a parameter or a written type that is not known.
    /// That may have been reported somewhere else, such as at a type with a broken member.
    /// </summary>
    private void DeclareIfTypeUnknown(ValueSymbol member)
    {
        if (DeclaringTypeOfMember(member) is { } type && (HasFailedParameterType(member) || !IsTypeInferred(member) && TypeOf(member) == TypeSymbol.Error))
            _unknownMembers.Add(type, NameOf(member));
    }

    /// <summary>
    /// Gets the name of <paramref name="member"/>, without the interface before it if it implements one of that explicitly.
    /// </summary>
    internal static string NameOf(ValueSymbol member) => member.ExplicitName?.Member ?? member.Name;

    /// <summary>
    /// Takes back what has been reported about the uses on <c>super</c> that were bound before every type was checked, if they
    /// turn out to be undecided (see <see cref="UnknownMembers.DecideUsesOnSuper"/>).
    /// </summary>
    private void ForgetErrorsOfUndecidedMembers()
    {
        DiagnosticBag[] reported = [_programDiagnostics, .. _bodies.Select(static body => body.Diagnostics)];
        foreach (var span in _unknownMembers.DecideUsesOnSuper())
        {
            foreach (var diagnostics in reported)
                diagnostics.RemoveIn(span, count: 0);
        }
    }

    /// <summary>
    /// Runs <paramref name="check"/>, which links <paramref name="member"/> of <paramref name="type"/> to what it overrides or
    /// implements and reports what is wrong with that. Where the name <see cref="UnknownMembers.IsUnchecked"/>, nothing is reported.
    /// </summary>
    /// <returns>Whether nothing is wrong. If something is, the caller calls <see cref="UnknownMembers.Add"/>.</returns>
    private bool CheckAgainstInherited(DeclaredTypeSymbol type, ValueSymbol member, Func<bool> check)
    {
        if (_unknownMembers.IsUnchecked(type, NameOf(member)))
        {
            // What seems to override nothing may override a member that is not known.
            var isValid = _body.Try(check) is { Value: true, Diagnostics.HasErrors: false };
            return _overridesOfNothing.Remove(member) || isValid;
        }

        var reported = _diagnostics.Count;
        return check() && !_diagnostics.HasErrorsAfter(reported);
    }
}
