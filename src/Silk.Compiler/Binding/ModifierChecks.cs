using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Checks the modifiers of declarations against <see cref="ModifierRules"/>, each other and the class around them. Whether a class with an
/// <c>open</c> member can be extended is left to <see cref="FinalClasses"/>.
/// </summary>
internal sealed class ModifierChecks(SourceText source, UnknownMembers unknown, FinalClasses finalClasses)
{
    /// <summary>Checks the modifiers of a declaration in <paramref name="container"/>, or at the top level.</summary>
    /// <returns>The modifiers without those that are repeated, or do not fit each other or the class.</returns>
    public List<Modifier> Check(
        DiagnosticBag diagnostics, IEnumerable<Modifier> modifiers, DeclarationKind declaration, DeclaredTypeSymbol? container, Token? member = null, ExplicitName? explicitName = null)
    {
        if (explicitName is not null)
        {
            var aboutUse = modifiers.ToLookup(static modifier => modifier.Kind.Visibility is not null || modifier.Kind is ModifierKind.Open or ModifierKind.Final or ModifierKind.Abstract);
            foreach (var modifier in aboutUse[true])
            {
                diagnostics.Report(
                    DiagnosticDescriptors.Binder.ModifierOfExplicitMember, modifier.Span, explicitName.Name, source.GetText(modifier.Span), explicitName.Interface);
            }

            modifiers = aboutUse[false];
        }

        var distinct = CheckWithoutRules(diagnostics, modifiers);
        if (declaration == DeclarationKind.Class || container is ClassSymbol && DeclarationKind.Inheritable.HasFlag(declaration))
            distinct = CheckInheritance(diagnostics, distinct, declaration, container as ClassSymbol, member?.Value as string);

        var around = container is null ? DeclarationKind.Program : ModifierRules.KindOf(container);
        foreach (var modifier in distinct)
        {
            var text = source.GetText(modifier.Span);
            if (ModifierRules.Find(modifier.Kind, declaration, around) is { } rule)
            {
                if (rule.Unsupported is { } describe)
                    diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, modifier.Span, describe(text));
            }
            else if (modifier.Kind == ModifierKind.Protected && declaration != DeclarationKind.LocalVariable && !ModifierRules.AppliesIn(modifier.Kind, around))
            {
                diagnostics.Report(DiagnosticDescriptors.Binder.ProtectedOutsideClass, modifier.Span);
            }
            else if (modifier.Kind == ModifierKind.Mutating && !ModifierRules.AppliesIn(modifier.Kind, around))
            {
                diagnostics.Report(DiagnosticDescriptors.Binder.MutatingOutsideStruct, modifier.Span);
            }
            else
            {
                diagnostics.Report(DiagnosticDescriptors.Binder.ModifierDoesNotApply, modifier.Span, text, ModifierRules.Describe(modifier.Kind, declaration, around));
            }
        }

        return distinct;
    }

    /// <summary>Reports the modifiers that no declaration can have: repeated ones, and a second visibility.</summary>
    /// <returns>The other modifiers.</returns>
    public List<Modifier> CheckWithoutRules(DiagnosticBag diagnostics, IEnumerable<Modifier> modifiers)
    {
        List<Modifier> distinct = [];
        foreach (var modifier in modifiers)
        {
            if (distinct.Exists(earlier => earlier.Kind == modifier.Kind))
                diagnostics.Report(DiagnosticDescriptors.Binder.RepeatedModifier, modifier.Span, source.GetText(modifier.Span));
            else if (modifier.Kind.Visibility is not null && distinct.Find(static earlier => earlier.Kind.Visibility is not null) is { } first)
                diagnostics.Report(DiagnosticDescriptors.Binder.ModifiersCannotBeCombined, modifier.Span, source.GetText(first.Span), source.GetText(modifier.Span));
            else
                distinct.Add(modifier);
        }

        return distinct;
    }

    /// <summary>Checks that the modifiers of a class, or of a member of one, can be combined and fit the class.</summary>
    /// <param name="type">The class around the declaration, or <see langword="null"/> at the top level.</param>
    /// <returns>The modifiers that are still certain.</returns>
    private List<Modifier> CheckInheritance(DiagnosticBag diagnostics, List<Modifier> modifiers, DeclarationKind declaration, ClassSymbol? type, string? member)
    {
        List<Modifier> valid = [];
        foreach (var (i, modifier) in modifiers.Index())
        {
            if (modifiers.Take(i).FirstOrDefault(earlier => ModifierAdvice.ExcludeEachOther(earlier.Kind, modifier.Kind, declaration == DeclarationKind.Class)) is { } first)
                diagnostics.Report(DiagnosticDescriptors.Binder.ModifiersCannotBeCombined, modifier.Span, source.GetText(first.Span), source.GetText(modifier.Span));
            else
                valid.Add(modifier);
        }

        // Which one of several the program means is not known, so nothing more is reported about them.
        if (valid.Count < modifiers.Count)
            return valid.FindAll(static modifier => modifier.Kind is not (ModifierKind.Open or ModifierKind.Final or ModifierKind.Abstract or ModifierKind.Override));
        if (type is null || member is null)
            return valid;

        if (valid.Find(static modifier => modifier.Kind == ModifierKind.Open) is { } open && !type.MayBeExtended)
        {
            finalClasses.AddOpenMember(type, member, open.Span);
            unknown.Add(type, member);
            valid.Remove(open);
        }

        // A property of the primary constructor is never 'abstract', whatever the class is.
        if (declaration != DeclarationKind.PropertyParameter && valid.Find(static modifier => modifier.Kind == ModifierKind.Abstract) is { } @abstract
            && !type.IsAbstract)
        {
            diagnostics.Report(
                DiagnosticDescriptors.Binder.AbstractMemberOfConcreteClass, @abstract.Span, member, type.Name, ModifierAdvice.InsteadOnClass(type, ModifierKind.Abstract));
            valid.Remove(@abstract);
        }

        return valid;
    }
}
