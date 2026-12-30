using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The declarations and checks of members that fail, so that the uses of the names report nothing more (see <see cref="UnknownMembers"/>).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Runs <paramref name="declare"/>, which declares the member <paramref name="name"/> of <paramref name="type"/>, and
    /// calls <see cref="UnknownMembers.Add"/> if that reports an error or the member <see cref="IsOpenInFinalClass"/>.
    /// </summary>
    private void DeclareMember(DeclaredTypeSymbol type, Token name, Action declare)
    {
        var reported = _diagnostics.Count;
        declare();
        var member = name.Value as string ?? "";
        if (_diagnostics.HasErrorsAfter(reported) || IsOpenInFinalClass(type, member))
            _unknownMembers.Add(type, member);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> is a class that cannot be extended and has declared an <c>open</c> member
    /// <paramref name="name"/> so far. Either of the two is wrong, whether <see cref="CheckFinalClasses"/> reports that or something else
    /// explains it.
    /// </summary>
    private bool IsOpenInFinalClass(DeclaredTypeSymbol type, string name)
        => type is ClassSymbol @class && _openMembersOfFinalClasses.GetValueOrDefault(@class, []).Exists(member => member.Name == name);

    /// <summary>
    /// Calls <see cref="UnknownMembers.Add"/> if <paramref name="member"/> has a parameter or a written type that is not known.
    /// That may have been reported somewhere else, such as at a type with a broken member.
    /// </summary>
    private void DeclareIfTypeUnknown(ValueSymbol member)
    {
        if (member.ContainingType is DeclaredTypeSymbol type && (member is FunctionSymbol { HasFailedParameterType: true } || !IsTypeInferred(member) && TypeOf(member) == TypeSymbol.Error))
            _unknownMembers.Add(type, member.SimpleName);
    }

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
}
