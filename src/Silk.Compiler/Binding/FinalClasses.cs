using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Reports where a program extends a class that cannot be extended, or gives it an <c>open</c> member. Nothing is reported for a
/// class that may be meant to be <c>abstract</c>.
/// </summary>
internal sealed class FinalClasses(DiagnosticBag diagnostics, ProgramTypes types, CoreTypes core)
{
    // The names of the 'open' members of each class, with where their 'open' is.
    private readonly Dictionary<ClassSymbol, List<(string Name, TextSpan Open)>> _openMembers = [];

    public void AddOpenMember(ClassSymbol type, string name, TextSpan open)
    {
        if (!_openMembers.TryGetValue(type, out var members))
            _openMembers.Add(type, members = []);
        members.Add((name, open));
    }

    /// <summary>
    /// Call it once the members of all types are checked, because only then is it known which classes leave out members.
    /// </summary>
    public void Check(IReadOnlySet<ClassSymbol> classesThatLeaveOutMembers)
    {
        foreach (var type in types.InOrder.OfType<ClassSymbol>())
        {
            // To make a final class of a cycle 'open' would not help.
            if (types.ListedBaseClassOf(type) is { MayBeExtended: false } listed && !types.IsOnCycleOfClasses(type) && !MayBeMeantToBeAbstract(listed, classesThatLeaveOutMembers))
            {
                diagnostics.Report(
                    DiagnosticDescriptors.Binder.FinalClassExtended, types.WhereListed(type, listed).Span, NamedType.Of(listed, core).Name, ModifierAdvice.InsteadOnClass(listed, ModifierKind.Open));
            }
        }

        foreach (var (type, members) in _openMembers.Where(entry => !MayBeMeantToBeAbstract(entry.Key, classesThatLeaveOutMembers)))
        {
            var advice = type.IsMarkedFinal ? $"'open'{ModifierAdvice.InsteadOnClass(type, ModifierKind.Open)}" : "'open' or 'abstract'";
            foreach (var (name, open) in members)
                diagnostics.Report(DiagnosticDescriptors.Binder.OpenMemberOfFinalClass, open, name, type.Name, advice);
        }
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> or a class above it leaves out a member. One that is marked <c>final</c> is not meant to be
    /// <c>abstract</c>.
    /// </summary>
    private bool MayBeMeantToBeAbstract(ClassSymbol type, IReadOnlySet<ClassSymbol> classesThatLeaveOutMembers)
    {
        // The classes above it can be a cycle.
        HashSet<ClassSymbol> seen = [];
        for (var current = type; current is { IsMarkedFinal: false } && seen.Add(current); current = types.ListedBaseClassOf(current))
        {
            if (classesThatLeaveOutMembers.Contains(current))
                return true;
        }

        return false;
    }
}
