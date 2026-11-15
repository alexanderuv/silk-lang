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
/// node. Each construct stops skipping at its recovery set: the end of the file, the closers
/// the open delimiters await (its own among them), and the starts of what can follow inside
/// it. A construct never consumes a closer it did not open; a closer nothing opened is
/// skipped as an error. A missing token is zero-width at the end of the previous token. No
/// token gets two diagnostics, and every parse loop consumes a token on each iteration or
/// exits.
/// </remarks>
internal sealed partial class Parser
{
    /// <summary>
    /// The closers the open delimiters await, innermost last.
    /// </summary>
    private readonly List<TokenKind> _awaitedClosers = [];

    /// <summary>
    /// The starts of the openers whose closer is in the source, from <see cref="PairDelimiters"/>.
    /// </summary>
    private readonly HashSet<int> _pairedOpeners = [];

    /// <summary>
    /// Consumes the opener at the current token and awaits <paramref name="closer"/>, until
    /// <see cref="ExpectCloser"/> closes it.
    /// </summary>
    private Token OpenDelimiter(TokenKind closer)
    {
        var opener = Advance();
        _awaitedClosers.Add(closer);
        return opener;
    }

    /// <summary>
    /// Expects the opener <paramref name="kind"/> and, when it is present, awaits
    /// <paramref name="closer"/>. A missing opener opens nothing, so the caller parses no
    /// content and closes it with <see cref="ExpectCloser"/>, which makes its closer missing too.
    /// </summary>
    private Token ExpectOpener(TokenKind kind, TokenKind closer, string? construct = null)
    {
        if (!Check(kind))
            return construct is null ? Expect(kind) : ExpectAfter(kind, construct);

        return OpenDelimiter(closer);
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

        Debug.Assert(_awaitedClosers is [.., var awaited] && awaited == kind, $"The innermost open delimiter does not await {kind}.");
        _awaitedClosers.RemoveAt(_awaitedClosers.Count - 1);
        return construct is null ? Expect(kind) : ExpectAfter(kind, construct);
    }

    /// <summary>
    /// Skips the tokens left before the closer of the delimiter <paramref name="opener"/>
    /// opened, when its content ends early, and returns them as one error node reported
    /// once, or <see langword="null"/> when none are left. When the source has the closer
    /// (see <see cref="PairDelimiters"/>), a run reaches it, and the tokens up to it are
    /// skipped. Otherwise the opener's closer is missing, and the
    /// run stops, as one that opened the delimiter would, at what can follow the delimiter:
    /// see <see cref="FollowsDelimiter"/>, and <paramref name="followedBy"/>, the token the
    /// construct's grammar puts after the closer, when it is not a <c>{</c>.
    /// </summary>
    private ErrorNode? SkipToCloser(Token opener, TokenKind? followedBy = null)
    {
        if (opener.IsMissing || IsAtRecoverySet(static _ => false))
            return null;

        if (_pairedOpeners.Contains(opener.Span.Start))
        {
            var skipped = SkipToErrorNode(static _ => false, DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
            Debug.Assert(Current.Kind == CloserOf(opener.Kind), "A paired opener's run ends at its closer.");
            return skipped;
        }

        var delimiterFollows = FollowsDelimiter(opener.Kind);
        Func<Parser, bool> follows = followedBy is { } kind ? p => delimiterFollows(p) || p.Check(kind) : delimiterFollows;
        return follows(this)
            ? null
            : SkipToErrorNode(follows, DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
    }

    /// <summary>
    /// What can follow a delimiter <paramref name="opener"/> opens, when its closer is
    /// missing: a declaration or a type member, and, after a <c>)</c>, a <c>{</c> that
    /// opens a body or a trailing lambda.
    /// </summary>
    private static Func<Parser, bool> FollowsDelimiter(TokenKind opener) => opener == TokenKind.OpenParen
        ? static p => IsAtDeclarationOrMemberStart(p) || p.Check(TokenKind.OpenBrace)
        : IsAtDeclarationOrMemberStart;

    /// <summary>
    /// Whether the current token starts a declaration or a type member.
    /// </summary>
    private static bool IsAtDeclarationOrMemberStart(Parser parser) =>
        IsAtTopLevelDeclarationStart(parser) || IsAtTypeMemberStart(parser);

    /// <summary>
    /// Whether a run skipping from the current token stops at once: at the end of the file,
    /// a closer an open delimiter awaits, or a token at which
    /// <paramref name="isInRecoverySet"/> holds.
    /// </summary>
    private bool IsAtRecoverySet(Func<Parser, bool> isInRecoverySet) =>
        IsAtEnd || IsAtAwaitedCloser() || isInRecoverySet(this);

    /// <summary>
    /// True if the current token is a closer an open delimiter awaits.
    /// </summary>
    private bool IsAtAwaitedCloser() => IsCloser(Current.Kind) && _awaitedClosers.Contains(Current.Kind);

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
    /// closer, the recovery set not applying inside it. A closer nothing awaits is skipped,
    /// and an opener with no closer in the source (see <see cref="PairDelimiters"/>) opens
    /// nothing. An operator spelled by several tokens is skipped as one,
    /// so the <c>=</c> that ends <c>&lt;=</c> is not taken for an assignment.
    /// </summary>
    private ImmutableArray<Token> SkipToRecoverySet(Func<Parser, bool> isInRecoverySet)
    {
        var start = _position;
        var opened = new List<TokenKind>();
        while (!IsAtEnd)
        {
            var kind = Current.Kind;
            if (IsCloser(kind) && opened.LastIndexOf(kind) is var at and >= 0)
                opened.RemoveRange(at, opened.Count - at);
            else if (IsCloser(kind) && _awaitedClosers.Contains(kind))
                break;
            else if (opened.Count == 0 && isInRecoverySet(this))
                break;
            else if (CloserOf(kind) is { } closer && _pairedOpeners.Contains(Current.Span.Start))
                opened.Add(closer);
            else if (MatchInfixOperator() is { Tokens.Length: > 1 } op)
            {
                _position += op.Tokens.Length;
                continue;
            }

            _position++;
        }

        return [.. _tokens.GetRange(start, _position - start)];
    }

    /// <summary>
    /// Pairs the source's delimiters: a closer pairs with the innermost open opener of its
    /// kind, closing the openers inside it, which then have no closer. Records the start of
    /// each opener that has one in <see cref="_pairedOpeners"/>. A run reaches an opener's
    /// closer exactly when the opener is paired: an awaited closer before it would have
    /// paired with the opener itself or closed it.
    /// </summary>
    private void PairDelimiters()
    {
        var open = new List<Token>();
        foreach (var token in _tokens)
        {
            if (CloserOf(token.Kind) is not null)
            {
                open.Add(token);
            }
            else if (IsCloser(token.Kind) && open.FindLastIndex(o => CloserOf(o.Kind) == token.Kind) is var at and >= 0)
            {
                _pairedOpeners.Add(open[at].Span.Start);
                open.RemoveRange(at, open.Count - at);
            }
        }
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
    /// Skips the current token and those after it up to <paramref name="isInRecoverySet"/>,
    /// as <see cref="SkipToRecoverySet"/> does, and reports the run once, with
    /// <paramref name="descriptor"/> over the whole of it. The run always takes the token it
    /// starts at, which is not the end of the file or a closer an open delimiter awaits.
    /// </summary>
    private (ImmutableArray<Token> Skipped, TextSpan Span, string Message) SkipRun(
        Func<Parser, bool> isInRecoverySet, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        var start = _position;
        var skipped = SkipToRecoverySet(p => p._position > start && isInRecoverySet(p));
        Debug.Assert(skipped.Length > 0, "A skipped run takes at least the token it starts at.");
        var span = TextSpan.FromBounds(skipped[0].Span.Start, skipped[^1].Span.End);
        return (skipped, span, ReportAtToken(start, descriptor, span, args));
    }
}
