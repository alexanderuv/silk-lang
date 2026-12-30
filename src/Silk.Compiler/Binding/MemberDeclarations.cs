using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.MemberChecks;

namespace Silk.Compiler.Binding;

/// <summary>
/// Declares the members of types, primary constructors included, and the properties and functions at the top level, and reports what is
/// wrong with their declarations. Bodies are not bound yet.
/// </summary>
/// <param name="inferType">Infers the type of a member from its body or initializer.</param>
internal sealed partial class MemberDeclarations(
    DiagnosticBag diagnostics,
    SourceText source,
    TopLevelScope topLevelScope,
    ProgramTypes types,
    WrittenTypes writtenTypes,
    UnknownMembers unknown,
    ModifierChecks modifierChecks,
    MemberChecks checks,
    BrokenNodes broken,
    Action<MemberSymbol, InferredType> inferType,
    CoreTypes core)
{
    /// <summary>
    /// Gets whether the body of <paramref name="type"/> declares a type with the name
    /// <paramref name="member"/>, that of a property or method, before it.
    /// </summary>
    private static bool IsNameOfEarlierType(Token member, DeclaredTypeSymbol? type)
        => type is ClassSymbol @class
            && @class.FindNestedType(member.Value as string ?? "") is { Declaration.Name.Span: var nested }
            && nested.Start < member.Span.Start;

    /// <summary>
    /// Finds the interface before the name of a member, or reports why the member cannot implement one of it.
    /// </summary>
    /// <param name="syntax">The interface and the dot after it.</param>
    /// <param name="name">The name of the member.</param>
    /// <param name="modifiers">The modifiers of the member.</param>
    /// <param name="extension">What the member is in a message if it is meant to extend the type before its name.</param>
    /// <param name="type">The type that declares the member.</param>
    /// <returns>
    /// The name of the member with its interface, which is not known after an error, or <see langword="null"/> if it is no
    /// explicit implementation, which has been reported.
    /// </returns>
    private ExplicitTarget? BindExplicitInterface(
        ExplicitInterface syntax, Token name, IReadOnlyList<Modifier> modifiers, string extension, DeclaredTypeSymbol type)
    {
        var member = name.Value as string ?? "";
        var span = syntax.Type.Span;
        var isOverride = modifiers.Any(static modifier => modifier.Kind == ModifierKind.Override);
        var written = WrittenNames.AsWritten(syntax.Type, source);
        var explicitName = new ExplicitName(written, written, member);
        var named = writtenTypes.Bind(diagnostics, syntax.Type, types.BodyOf(type));
        if (named is NamedTypeSymbol { IsInterface: true } @interface && type.Interfaces.Any(listed => listed.AllInterfaces.Prepend(listed).Contains(@interface)))
            return new ExplicitTarget(new ExplicitName(written, @interface.FullName, member), @interface);

        // The member may be meant to be one of the type. That is not always reported here.
        unknown.Add(type, member);
        if (!isOverride)
        {
            if (named != TypeSymbol.Error)
                ReportUnsupported(TextSpan.FromBounds(span.Start, name.Span.End), extension);
            modifierChecks.CheckWithoutRules(diagnostics, modifiers);
            return null;
        }

        if (named == TypeSymbol.Error)
            return new ExplicitTarget(explicitName, Interface: null);

        if (!named.IsInterface)
            diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitInterfaceExpected, span, written);
        else if (!type.HasUnknownSupertypes)
            diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceNotListed, span, type.Name, written, explicitName.Name);
        return new ExplicitTarget(explicitName, Interface: null);
    }

    /// <summary>
    /// Calls <see cref="UnknownMembers.Add"/> if <paramref name="member"/> has a parameter or a written type that is not known.
    /// That may have been reported somewhere else, such as at a type with a broken member.
    /// </summary>
    private void DeclareIfTypeUnknown(MemberSymbol member)
    {
        if (member.ContainingType is DeclaredTypeSymbol type && (member is FunctionSymbol { HasFailedParameterType: true } || !member.IsTypeInferred && member.Type == TypeSymbol.Error))
            unknown.Add(type, member.SimpleName);
    }

    private void ReportNotInInterface(TextSpan span, string part)
        => diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceCannotHave, span, part);

    /// <summary>
    /// Reports a <c>private</c> member of an interface, named at <paramref name="span"/>, that has no body: no other type can
    /// implement it. An <c>override</c> cannot be <c>private</c> anyway, which is reported once it is known
    /// what it overrides.
    /// </summary>
    private void CheckPrivateMember(IReadOnlyList<Modifier> modifiers, bool hasBody, TextSpan span)
    {
        if (!hasBody
            && modifiers.Any(static modifier => modifier.Kind == ModifierKind.Private)
            && !modifiers.Any(static modifier => modifier.Kind == ModifierKind.Override))
        {
            diagnostics.Report(DiagnosticDescriptors.Binder.PrivateInterfaceMemberWithoutBody, span);
        }
    }

    private void ReportUnsupported(TextSpan span, string what)
        => diagnostics.Report(DiagnosticDescriptors.Binder.UnsupportedConstruct, span, what);
}
