namespace Silk.Compiler.References;

/// <summary>
/// What a program is told when it uses a .NET type or member that its author marked with
/// <c>[Obsolete]</c> or <c>[Experimental]</c> (rule 10.4.5).
/// </summary>
/// <param name="Kind">Which attribute it is, and whether using what it marks is an error.</param>
/// <param name="Text">
/// The message of an <c>[Obsolete]</c>, <see langword="null"/> if it has none, or the
/// diagnostic id of an <c>[Experimental]</c>.
/// </param>
internal sealed record UsageNotice(UsageNoticeKind Kind, string? Text);

/// <summary>
/// The kinds of <see cref="UsageNotice"/>.
/// </summary>
internal enum UsageNoticeKind
{
    /// <summary>An <c>[Obsolete]</c> type or member, which can still be used.</summary>
    Obsolete,

    /// <summary>An <c>[Obsolete]</c> type or member whose attribute asks for an error.</summary>
    ObsoleteAsError,

    /// <summary>An <c>[Experimental]</c> type or member.</summary>
    Experimental,
}
