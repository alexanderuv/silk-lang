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
/// The declarations of members in an interface, and of members that implement one of an interface explicitly.
/// </summary>
internal sealed partial class Binder
{
    // The explicit implementations that each type declares, in source order, with the interface before their names. What they
    // implement is known only once every interface has its members.
    private readonly Dictionary<DeclaredTypeSymbol, List<(ValueSymbol Member, NamedTypeSymbol Interface)>> _explicitMembersToAdd = [];

    /// <summary>
    /// Binds <paramref name="syntax"/>, the interface before <paramref name="name"/>, that of a member of
    /// <paramref name="type"/>, or reports why the member cannot implement one of it.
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
        var written = WrittenName(syntax.Type);
        var explicitName = new ExplicitName(written, written, member);
        var named = BindType(syntax.Type, _types.BodyOf(type));
        if (named is NamedTypeSymbol { IsInterface: true } @interface && type.Interfaces.Any(listed => listed.AllInterfaces.Prepend(listed).Contains(@interface)))
            return new ExplicitTarget(new ExplicitName(written, @interface.FullName, member), @interface);

        // The member may be meant to be one of the type. That is not always reported here.
        _unknownMembers.Add(type, member);
        if (!isOverride)
        {
            if (named != TypeSymbol.Error)
                ReportUnsupported(TextSpan.FromBounds(span.Start, name.Span.End), extension);
            BindModifiers(modifiers);
            return null;
        }

        if (named == TypeSymbol.Error)
            return new ExplicitTarget(explicitName, Interface: null);

        if (!named.IsInterface)
            _diagnostics.Report(DiagnosticDescriptors.Binder.ExplicitInterfaceExpected, span, written);
        else if (!type.HasUnknownSupertypes)
            _diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceNotListed, span, type.Name, written, explicitName.Name);
        return new ExplicitTarget(explicitName, Interface: null);
    }

    private string WrittenName(TypeSyntax type) => type switch
    {
        SimpleTypeSyntax { TypeArguments: null, Name.Value: string name } => name,
        QualifiedTypeSyntax qualified => $"{WrittenName(qualified.Left)}.{WrittenName(qualified.Right)}",
        _ => _source.GetText(type.Span),
    };

    /// <summary>
    /// Declares a method of <paramref name="type"/> that has <paramref name="explicitInterface"/> before its name. Its body is
    /// bound later, also after an error.
    /// </summary>
    private void BindExplicitMethod(FunctionDeclaration declaration, ExplicitInterface explicitInterface, DeclaredTypeSymbol type)
    {
        if (BindExplicitInterface(explicitInterface, declaration.Name, declaration.Modifiers, "An extension function", type) is not { } target)
            return;

        CheckModifiers(declaration.Modifiers, ModifierTarget.Method, type, declaration.Name, target.Name);
        foreach (var constraint in declaration.Constraints)
            ReportUnsupported(constraint.Span, "A constraint on a method");

        var method = (MethodSymbol)BindSignature(declaration, type, target.Name);
        _declaredFunctions.Add(method);
        AddExplicitMember(type, method, target);
    }

    /// <summary>
    /// Reports that <paramref name="parameter"/>, a property of the primary constructor of <paramref name="type"/>, has
    /// <paramref name="explicitInterface"/> before its name. The constructor has no name for such a parameter that a call
    /// could use.
    /// </summary>
    private void ReportExplicitPropertyInConstructor(PrimaryConstructorParameter parameter, ExplicitInterface explicitInterface, DeclaredTypeSymbol type)
    {
        BindModifiers(parameter.Modifiers);
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.ExplicitPropertyInConstructor, parameter.Name.Span, $"{WrittenName(explicitInterface.Type)}.{parameter.Name.Value}", type.Name);
    }

    private void ReportNotInInterface(TextSpan span, string part)
        => _diagnostics.Report(DiagnosticDescriptors.Binder.InterfaceCannotHave, span, part);

    /// <summary>
    /// Adds <paramref name="method"/> to its interface, and reports what is wrong with it there. What it overrides is found
    /// once every interface has its members (see <see cref="CheckInterfaceMembers"/>).
    /// </summary>
    private void BindInterfaceMethod(MethodSymbol method, FunctionDeclaration declaration, bool isNameFree)
    {
        var type = method.DeclaringType;
        CheckPrivateMember(declaration.Modifiers, declaration.Body is not null, declaration.Name.Span);
        if (_core.HasSignatureOfAny(method) || _core.HidesMethodOfAny(method))
        {
            // The methods of 'Any' are members of every value of the interface, so whether a call means this one is not known.
            if (isNameFree)
                _diagnostics.Report(DiagnosticDescriptors.Binder.HidesInheritedMember, declaration.Name.Span, method.Name, "method", TypeSymbol.Any.Name);
            return;
        }

        type.AddMethod(method, replaced: null);
    }

    /// <summary>
    /// Checks the parts of <paramref name="property"/>, one of an interface that <paramref name="syntax"/> declares: it has
    /// no initializer and no backing field, and a default one has a body for each of its accessors.
    /// </summary>
    /// <param name="syntax">The declaration.</param>
    /// <param name="property">The property.</param>
    /// <param name="fieldUse">Where an accessor uses <c>field</c>, or <see langword="null"/> if none does.</param>
    private void CheckInterfaceProperty(PropertyDeclaration syntax, PropertySymbol property, TextSpan? fieldUse)
    {
        if (syntax.Initializer is { Span: var initializer })
            ReportNotInInterface(initializer, "a property initializer");
        if (fieldUse is { } span)
            ReportNotInInterface(span, "a backing field");
        else if (property is { HasCustomAccessor: true } && (property.Getter.IsGenerated || property.Setter is { IsGenerated: true }))
            _diagnostics.Report(DiagnosticDescriptors.Binder.DefaultPropertyWithoutBody, property.DeclaredAt, property.Name);
        if (property.ExplicitName is null)
        {
            CheckPrivateMember(syntax.Modifiers, property.HasCustomAccessor || syntax.Initializer is not null, syntax.Name.Span);
        }
        else if (property is { HasCustomAccessor: false } && syntax is { Initializer: null, Type: not null })
        {
            _diagnostics.Report(DiagnosticDescriptors.Binder.MissingBody, property.DeclaredAt, property.Name);
        }
    }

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
            _diagnostics.Report(DiagnosticDescriptors.Binder.PrivateInterfaceMemberWithoutBody, span);
        }
    }

    /// <summary>
    /// The name of a member that implements one of an interface explicitly, and the interface, or <see langword="null"/> after
    /// an error.
    /// </summary>
    private readonly record struct ExplicitTarget(ExplicitName Name, NamedTypeSymbol? Interface);
}
