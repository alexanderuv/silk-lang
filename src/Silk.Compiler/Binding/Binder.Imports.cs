using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The checks of the imports, and of a type name that means several types.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Reports the imports that failed.
    /// </summary>
    private void CheckImports()
    {
        foreach (var failed in _types.FailedImports)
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
            _diagnostics.Add(InaccessibleError(parts[known].Span, names[known], hidden, new UseSite(_topLevelScope, Receiver: null)));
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
            var member = _members.FindMember(type, names[known]);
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

        var (span, name) = (parts[known].Span, names[known]);
        var notes = type is not null ? []
            : known > 0 ? NotesOnSimilarIn(string.Join('.', names[..known]), span, name)
            : NotesOnSimilar(span, name, _types.NamesIn(""), name => FindTypeOrNamespace(name, _topLevelScope) is not null);
        _diagnostics.Report(DiagnosticDescriptors.Binder.ImportNotFound, span, notes, import.Name.FullName, string.Join('.', names[..(known + 1)]));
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
