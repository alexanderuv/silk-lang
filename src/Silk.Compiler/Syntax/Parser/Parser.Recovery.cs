using System.Collections.Immutable;
using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Error recovery: which closers the open delimiters await, and how a construct skips the
/// tokens it cannot parse.
/// </summary>
/// <remarks>
/// Recovery follows these rules. Every source token belongs to exactly one node or error
/// node. Each construct stops skipping at its recovery set: its own closer, the closers of
/// the constructs around it, and the starts of what can follow inside it. A construct
/// never consumes a closer it did not open; a closer nothing opened is skipped as an
/// error. A missing token is zero-width at the end of the previous token. No token gets
/// two diagnostics, and every parse loop consumes a token on each iteration or exits.
/// </remarks>
internal sealed partial class Parser
{
    /// <summary>
    /// A closer an open delimiter awaits, and whether it closes a type body.
    /// </summary>
    private readonly record struct AwaitedCloser(TokenKind Kind, bool ClosesTypeBody);

    /// <summary>
    /// The closers the open delimiters await, innermost last.
    /// </summary>
    private readonly List<AwaitedCloser> _awaitedClosers = [];

    /// <summary>
    /// Consumes the opener at the current token and awaits <paramref name="closer"/>.
    /// </summary>
    private Token OpenDelimiter(TokenKind closer, bool closesTypeBody = false)
    {
        var opener = Advance();
        AwaitCloser(closer, closesTypeBody);
        return opener;
    }

    /// <summary>
    /// Awaits <paramref name="closer"/> for the opener just consumed, until
    /// <see cref="ExpectCloser"/> closes it.
    /// </summary>
    private void AwaitCloser(TokenKind closer, bool closesTypeBody = false) => _awaitedClosers.Add(new(closer, closesTypeBody));

    /// <summary>
    /// True if an open delimiter awaits <paramref name="closer"/>.
    /// </summary>
    private bool IsAwaited(TokenKind closer) => _awaitedClosers.Exists(awaited => awaited.Kind == closer);

    /// <summary>
    /// True if the innermost open brace is a type body's, so a member can start here.
    /// </summary>
    private bool IsInTypeBody => _awaitedClosers.FindLast(awaited => awaited.Kind == TokenKind.CloseBrace).ClosesTypeBody;

    /// <summary>
    /// Skips what is left before the closer <paramref name="kind"/> of the delimiter
    /// <paramref name="opener"/> opened, when its content ends early, and returns it as one
    /// error node reported once, or <see langword="null"/> when nothing is left. The skipping
    /// stops at the closer, a closer an enclosing delimiter awaits, the end of the file, the
    /// start of a declaration, or where <paramref name="isInFollowSet"/> holds: a token that
    /// follows the delimiter when its closer is missing, such as a parameter list's body.
    /// </summary>
    private ErrorNode? SkipToCloser(Token opener, TokenKind kind, Func<Parser, bool>? isInFollowSet = null)
    {
        if (opener.IsMissing || IsAtEnd || IsAtAwaitedCloser() || IsAtCloserRecoveryPoint(this))
            return null;

        return SkipToErrorNode(IsAtCloserRecoveryPoint, DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());

        bool IsAtCloserRecoveryPoint(Parser parser) =>
            parser.Check(kind) || IsAtDeclarationOrMemberStart(parser) || isInFollowSet?.Invoke(parser) == true;
    }

    /// <summary>
    /// Whether a declaration, or in a type body a member, starts at the current token on a
    /// new line. Recovery inside a construct leaves such a token to the block, type body or
    /// file around it, where it parses.
    /// </summary>
    private static bool IsAtDeclarationOrMemberStart(Parser parser) =>
        parser.IsAtStartOfLine()
            && (parser.IsAtDeclarationStart() || parser.IsInTypeBody && IsAtTypeMemberStart(parser));

    /// <summary>
    /// Expects the opener <paramref name="kind"/> and, when it is present, awaits
    /// <paramref name="closer"/>. A missing opener opens nothing, so the caller parses no
    /// content and closes it with <see cref="ExpectCloser"/>, which makes its closer missing too.
    /// </summary>
    private Token ExpectOpener(TokenKind kind, TokenKind closer, string? construct = null, bool closesTypeBody = false)
    {
        if (!Check(kind))
            return construct is null ? Expect(kind) : ExpectAfter(kind, construct);

        return OpenDelimiter(closer, closesTypeBody);
    }

    /// <summary>
    /// Expects the closer <paramref name="kind"/> of the delimiter <paramref name="opener"/>
    /// opened, reporting it after <paramref name="construct"/> when given. When the opener is
    /// missing, so is the closer: it is placed where the opener is, which already has a
    /// diagnostic, and a closer found here is left to whatever opened it.
    /// </summary>
    private Token ExpectCloser(Token opener, TokenKind kind, string? construct = null)
    {
        if (opener.IsMissing)
            return Token.Missing(kind, PreviousTokenEnd);

        Debug.Assert(_awaitedClosers is [.., var awaited] && awaited.Kind == kind, $"The innermost open delimiter does not await {kind}.");
        _awaitedClosers.RemoveAt(_awaitedClosers.Count - 1);
        return construct is null ? Expect(kind) : ExpectAfter(kind, construct);
    }

    /// <summary>
    /// True if the current token is a closer an open delimiter awaits.
    /// </summary>
    private bool IsAtAwaitedCloser() => IsCloser(Current.Kind) && IsAwaited(Current.Kind);

    private static bool IsCloser(TokenKind kind) =>
        kind is TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace
            or TokenKind.StringEnd or TokenKind.InterpolationEnd;

    /// <summary>
    /// The closer an opener awaits, or <see langword="null"/> when the token opens nothing.
    /// </summary>
    private static TokenKind? CloserOf(TokenKind opener) => opener switch
    {
        TokenKind.OpenParen => TokenKind.CloseParen,
        TokenKind.OpenBracket or TokenKind.QuestionOpenBracket => TokenKind.CloseBracket,
        TokenKind.OpenBrace => TokenKind.CloseBrace,
        TokenKind.StringStart => TokenKind.StringEnd,
        TokenKind.InterpolationStart => TokenKind.InterpolationEnd,
        _ => null,
    };

    /// <summary>
    /// Skips the tokens from the current one up to the end of the file, a closer an open
    /// delimiter awaits, or a token at which <paramref name="isInRecoverySet"/> holds, and
    /// returns them. A delimiter the skipped tokens open is skipped whole, up to its own
    /// closer, the recovery set not applying inside it. A closer nothing awaits is skipped.
    /// </summary>
    private ImmutableArray<Token> SkipToRecoverySet(Func<Parser, bool> isInRecoverySet)
    {
        var skipped = ImmutableArray.CreateBuilder<Token>();
        var opened = new List<TokenKind>();
        while (!IsAtEnd)
        {
            var kind = Current.Kind;
            if (IsCloser(kind) && opened.LastIndexOf(kind) is var at and >= 0)
                opened.RemoveRange(at, opened.Count - at);
            else if (IsCloser(kind) && IsAwaited(kind))
                break;
            else if (opened.Count == 0 && isInRecoverySet(this))
                break;
            else if (CloserOf(kind) is { } closer)
                opened.Add(closer);

            skipped.Add(Advance());
        }

        return skipped.ToImmutable();
    }

    /// <summary>
    /// Skips the tokens from the current one up to <paramref name="isInRecoverySet"/>, as
    /// <see cref="SkipToRecoverySet"/> does, and returns them as one error node.
    /// </summary>
    private ErrorNode SkipToErrorNode(Func<Parser, bool> isInRecoverySet, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        var (skipped, span, message) = SkipRun(isInRecoverySet, descriptor, args);
        return new ErrorNode(span, message, [], skipped);
    }

    /// <summary>
    /// Skips the tokens from the current one up to <paramref name="isInRecoverySet"/>, as
    /// <see cref="SkipToRecoverySet"/> does, and reports the run once, with
    /// <paramref name="descriptor"/> over the whole of it. The current token must not be in
    /// the recovery set, so that at least it is skipped.
    /// </summary>
    private (ImmutableArray<Token> Skipped, TextSpan Span, string Message) SkipRun(
        Func<Parser, bool> isInRecoverySet, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        var start = _position;
        var skipped = SkipToRecoverySet(isInRecoverySet);
        Debug.Assert(skipped.Length > 0, "A skipped run takes at least the token it starts at.");
        var span = TextSpan.FromBounds(skipped[0].Span.Start, skipped[^1].Span.End);
        return (skipped, span, ReportAtToken(start, descriptor, span, args));
    }
}
