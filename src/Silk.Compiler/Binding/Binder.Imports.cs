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
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

/// <summary>
/// The namespace of the file, its imports, and the types that a simple name refers to because
/// of them.
/// </summary>
internal sealed partial class Binder
{
    // The types imported by name or alias, by that name. The name of an import that failed is
    // here too, as an erroneous type, so that its uses report nothing more.
    private readonly Dictionary<string, ImportedType> _importedTypes = new(StringComparer.Ordinal);
    // The imported namespaces, in source order.
    private readonly List<string> _importedNamespaces = [];
    // The imports whose types a class or interface may inherit, by the names that they declare. What it extends is
    // known only after the imports, so each is bound when a header needs it, or else after the others.
    private readonly Dictionary<string, List<ImportDirective>> _postponedImports = new(StringComparer.Ordinal);
    // Which names of the program are resolved, as far as no other name is needed for them.
    private ResolvedNames _resolved;
    // The imports that failed, which are reported once every header is known.
    private readonly List<FailedImport> _failedImports = [];

    /// <summary>
    /// Reports the imports that failed.
    /// </summary>
    private void CheckImports()
    {
        foreach (var failed in _failedImports)
        {
            var import = failed.Import;
            var token = import.DeclaredName;
            var name = token.Value as string ?? "";
            switch (failed)
            {
                case FailedImport.Duplicate:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.DuplicateSymbol, token.Span, name);
                    break;
                case FailedImport.NameTaken { Earlier: var earlier }:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.ImportedNameTaken, token.Span, name, earlier.FullName);
                    break;
                case FailedImport.NamespaceAlias:
                    _diagnostics.Report(DiagnosticDescriptors.Binder.NamespaceAlias, token.Span, import.Name.FullName);
                    break;
                case FailedImport.Ambiguous { Index: var index, Nested: var nested, Other: var other }:
                    ReportAmbiguousNestedType(nested, other, import.Name.Parts[index].Span, _topLevelScope, isImport: true);
                    break;
                case FailedImport.NotFound notFound:
                    ReportImportNotFound(notFound);
                    break;
                default:
                    throw new UnreachableException($"Unexpected failure '{failed}'.");
            }
        }
    }

    /// <summary>
    /// Reports why an import names neither a type nor a namespace, at the first part of the name that is wrong.
    /// </summary>
    private void ReportImportNotFound(FailedImport.NotFound failed)
    {
        var (import, type, known, isMember, hidden, unusable) = failed;
        var parts = import.Name.Parts;
        string[] names = [.. import.Name.Names];
        if (hidden is not null)
        {
            ReportInaccessible(parts[known].Span, names[known], hidden, new UseSite(_topLevelScope, Receiver: null));
            return;
        }

        if (unusable is var (declaring, obstacle))
        {
            ReportObstacle(parts[known].Span, declaring, names[known], obstacle);
            return;
        }

        if (isMember && type is not null)
        {
            if (known == names.Length - 1)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.ImportOfMember, parts[known].Span, import.Name.FullName, type.Name);
                return;
            }

            known++;
        }
        else if (type is { Type: not DeclaredTypeSymbol })
        {
            var member = FindMember(type, names[known]);
            if (member is { IsUsable: false, Member: { Kind: MetadataMemberKind.NestedType or MetadataMemberKind.GenericNestedType } nested })
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.InaccessibleMember, parts[known].Span, nested.Name, nested.Visibility);
                return;
            }

            if (member is not null && known == names.Length - 1)
            {
                _diagnostics.Report(DiagnosticDescriptors.Binder.ImportOfMember, parts[known].Span, import.Name.FullName, type.Name);
                return;
            }

            // A member exists, but nothing is in it.
            if (member is not null)
                known++;
        }
        else if (type is null && FindInternalType(names) is { } index)
        {
            ReportInternalType(parts[index].Span, names[index]);
            return;
        }

        _diagnostics.Report(
            DiagnosticDescriptors.Binder.ImportNotFound, parts[known].Span, import.Name.FullName, string.Join('.', names[..(known + 1)]));
    }

    /// <summary>
    /// Gets the one type that <paramref name="lookup"/> found, or
    /// <see langword="null"/> after reporting at <paramref name="span"/> that it is ambiguous.
    /// The result of an import that failed is <see langword="null"/> too.
    /// </summary>
    /// <param name="lookup">What the name refers to.</param>
    /// <param name="span">Where the name is.</param>
    /// <param name="scope">The scope that it is written in.</param>
    /// <param name="expression">The context of the expression that it is in, or <see langword="null"/> where only a type can be meant.</param>
    private NamedType? GetOnlyType(TypeLookup lookup, TextSpan span, Scope scope, BindingContext? expression = null)
    {
        if (lookup.IsAmbiguous)
        {
            var canWriteFullName = lookup.Types[..2].All(type => LeadsTo(type.FullName.Split('.'), type.Type, scope, expression));
            _diagnostics.Report(
                DiagnosticDescriptors.Binder.AmbiguousTypeName,
                span,
                lookup.Name,
                TokenSpelling.InCode(lookup.Types[0].FullName),
                TokenSpelling.InCode(lookup.Types[1].FullName),
                canWriteFullName ? "; write the full name" : "");
            return null;
        }

        return lookup.IsErroneous ? null : lookup.Types[0];
    }
}
