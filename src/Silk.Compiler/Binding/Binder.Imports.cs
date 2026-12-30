using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Binding.UnusableMembers;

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
                    // An import takes only the full name.
                    _diagnostics.Add(AmbiguousStaticError(
                        nested.Definition!.Name, import.Name.Parts[index].Span, nested.Definition.DeclaringType!, other, static type => type.FullName));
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
        else if (type is null && _types.FindInternalType(names) is { } index)
        {
            _diagnostics.Add(InternalTypeError(parts[index].Span, names[index]));
            return;
        }

        var (span, name) = (parts[known].Span, names[known]);
        var notes = type is null ? _writtenTypes.NotesOnSimilarIn(_diagnostics, string.Join('.', names[..known]), span, name) : [];
        _diagnostics.Report(DiagnosticDescriptors.Binder.ImportNotFound, span, notes, import.Name.FullName, string.Join('.', names[..(known + 1)]));
    }
}
