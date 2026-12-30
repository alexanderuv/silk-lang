using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The notes that suggest another name for one that means nothing.
/// </summary>
internal static class SimilarNameNotes
{
    /// <summary>
    /// Gets a note that suggests the one of <paramref name="names"/> that is most like <paramref name="written"/> and that
    /// <paramref name="isFound"/>, the lookup that failed, would find. There is none if two are equally close.
    /// </summary>
    public static ImmutableArray<DiagnosticNote> NotesOnSimilar(
        DiagnosticBag diagnostics, TextSpan span, string written, IEnumerable<string> names, Func<string, bool>? isFound = null)
        => !diagnostics.AreDiscarded && SimilarName.Find(written, names, isFound ?? (static _ => true)) is { } similar
            ? [new(span, $"Did you mean '{TokenSpelling.InCode(similar)}'?")]
            : [];
}
