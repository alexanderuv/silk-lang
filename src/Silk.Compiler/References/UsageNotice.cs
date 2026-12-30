using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.References;

/// <summary>
/// What a program is told when it uses a .NET type or member that is marked with <c>[Obsolete]</c> or
/// <c>[Experimental]</c>.
/// </summary>
/// <param name="Text">
/// The message of an <c>[Obsolete]</c>, if it has one, or the diagnostic id of an <c>[Experimental]</c>.
/// </param>
internal sealed record UsageNotice(UsageNoticeKind Kind, string? Text)
{
    public Diagnostic DiagnosticAt(TextSpan span, string name) => Kind switch
    {
        UsageNoticeKind.Obsolete => new(DiagnosticDescriptors.Binder.Obsolete, span, notes: [], name, Reason),
        UsageNoticeKind.ObsoleteAsError => new(DiagnosticDescriptors.Binder.ObsoleteAsError, span, notes: [], name, Reason),
        UsageNoticeKind.Experimental => new(DiagnosticDescriptors.Binder.Experimental, span, notes: [], name, Text ?? ""),
        _ => throw new UnreachableException($"Unexpected notice '{Kind}'."),
    };

    private string Reason => string.IsNullOrEmpty(Text) ? "" : $": {Text}";
}

internal enum UsageNoticeKind
{
    Obsolete,

    /// <summary>An <c>[Obsolete]</c> type or member whose attribute asks for an error.</summary>
    ObsoleteAsError,

    Experimental,
}
