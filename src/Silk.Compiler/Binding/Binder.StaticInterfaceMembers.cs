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
/// The static members and nested types of .NET interfaces that an interface of the program has too, because it extends them. A
/// class or struct does not have those of its interfaces.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Reports the use at <paramref name="span"/> of <paramref name="nested"/>, a type nested in <paramref name="outer"/>, if
    /// it can mean another one as well (see <see cref="ProgramTypes.FindAmbiguousNestedType"/>).
    /// </summary>
    /// <returns>Whether there is another one.</returns>
    private bool ReportAmbiguousNestedType(NamedType outer, NamedType nested, TextSpan span, Scope scope, BindingContext? expression = null, bool isImport = false)
    {
        if (_types.FindAmbiguousNestedType(outer, nested, scope, isTypeName: expression is null) is not { } other)
            return false;

        ReportAmbiguousNestedType(nested, other, span, scope, expression, isImport);
        return true;
    }

    /// <summary>
    /// Reports that the name of <paramref name="nested"/>, a type nested in an interface, can also mean a type or member of
    /// <paramref name="other"/>, which is not related to that interface.
    /// </summary>
    private void ReportAmbiguousNestedType(NamedType nested, MetadataTypeSymbol other, TextSpan span, Scope scope, BindingContext? expression = null, bool isImport = false)
        // An import takes only the full name.
        => _diagnostics.Add(AmbiguousStaticError(
            nested.Definition!.Name, span, nested.Definition.DeclaringType!, other, type => isImport ? type.FullName : FindNameIn(_types, type.SilkType, scope, HiddenNamesAt(expression))));

    /// <summary>
    /// Gets the error that <paramref name="name"/>, used at <paramref name="span"/>, can mean a member or type of <paramref name="first"/> or of
    /// <paramref name="second"/>. <paramref name="findName"/> finds the name that leads to each of them there.
    /// </summary>
    private static Diagnostic AmbiguousStaticError(string name, TextSpan span, NamedTypeSymbol first, NamedTypeSymbol second, Func<NamedTypeSymbol, string?> findName)
    {
        var (firstName, secondName) = (findName(first), findName(second));
        return new(
            DiagnosticDescriptors.Binder.AmbiguousStaticMember,
            span,
            notes: [],
            name,
            TokenSpelling.InCode(firstName ?? first.FullName),
            TokenSpelling.InCode(secondName ?? second.FullName),
            firstName is null || secondName is null ? "" : "; use it through one of these interfaces");
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> is an interface that does not have <paramref name="member"/>, one of the interfaces
    /// that it extends, because a member of a .NET interface between the two hides it: a static one or a type, or a method or
    /// event if it is a property. A class or struct still has it, and <c>super</c> still runs it, since an explicit
    /// override may need it.
    /// </summary>
    private bool IsHiddenInDotNet(NamedTypeSymbol type, ValueSymbol member)
    {
        return type.IsInterface
            && member.ContainingType is MetadataTypeSymbol { IsInterface: true } declaring
            && type.AllInterfaces.Prepend(type).OfType<MetadataTypeSymbol>().Any(other => other.AllInterfaces.Contains(declaring) && type.CanUse(other) && Hides(other));

        bool Hides(MetadataTypeSymbol hiding) => member is FunctionSymbol
            ? hiding.Methods.Any(method => method.IsNamed(member.Name) && method.IsStatic && MemberSignatures.AreSameMember(method, member))
            : hiding.Methods.Any(method => method.IsNamed(member.Name) && method.Implemented.IsEmpty)
                || hiding.FindOtherMember(member.Name) is { IsPublic: true } and ({ IsStatic: true } or { Kind: MetadataMemberKind.Event });
    }

    /// <summary>
    /// Finds the static member that <paramref name="type"/> inherits, if it is an interface, and that <paramref name="member"/>,
    /// one that it declares, would hide.
    /// </summary>
    private ValueSymbol? FindStaticHiddenBy(DeclaredTypeSymbol type, Symbol member)
    {
        if (type is not InterfaceSymbol extending)
            return null;

        var scope = _types.MembersOf(type);
        return MembersOfTypes.StaticValuesOf(type.AllInterfaces, member.Name, scope) is [var value, ..]
            ? value
            : MembersOfTypes.StaticMethodsOfInterfaces(extending, member.Name, scope)
                .FirstOrDefault(hidden => hidden.Hiders.IsEmpty && (member is not FunctionSymbol method || MemberSignatures.AreSame(hidden, method, LookupLevels.Of(type))));
    }
}
