using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.InteropServices;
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
    /// Consumes the opener at the current token and awaits its closer, until
    /// <see cref="ExpectCloser"/> closes it.
    /// </summary>
    private Token OpenDelimiter()
    {
        var opener = Advance();
        _awaitedClosers.Add(CloserOf(opener.Kind) ?? throw new UnreachableException($"{opener.Kind} opens nothing."));
        return opener;
    }

    /// <summary>
    /// Expects the opener <paramref name="kind"/> and, when it is present, awaits its
    /// closer. A missing opener opens nothing, so the caller parses no content and closes it
    /// with <see cref="ExpectCloser"/>, which makes its closer missing too.
    /// </summary>
    private Token ExpectOpener(TokenKind kind, string? construct = null)
    {
        if (!Check(kind))
            return construct is null ? Expect(kind) : ExpectAfter(kind, construct);

        return OpenDelimiter();
    }

    /// <summary>
    /// Expects the closer of the delimiter <paramref name="opener"/> opened, reporting it
    /// after <paramref name="construct"/> when given. When the opener is missing, so is the
    /// closer: it is placed where the opener is, which already has a diagnostic, and a
    /// closer found here is left to whatever opened it.
    /// </summary>
    private Token ExpectCloser(Token opener, string? construct = null)
    {
        var kind = CloserOf(opener.Kind) ?? throw new UnreachableException($"{opener.Kind} opens nothing.");
        if (opener.IsMissing)
            return Token.Missing(kind, PreviousTokenEnd);

        Debug.Assert(_awaitedClosers is [.., var awaited] && awaited == kind, $"The innermost open delimiter does not await {kind}.");
        _awaitedClosers.RemoveAt(_awaitedClosers.Count - 1);
        return construct is null ? Expect(kind) : ExpectAfter(kind, construct);
    }

    /// <summary>
    /// Skips the tokens left before the closer of the delimiter <paramref name="opener"/>
    /// opened, when its content ends early, and returns them as one error node reported
    /// once, or <see langword="null"/> when none are left. Only an opener whose closer is in
    /// the source (see <see cref="PairDelimiters"/>) delimits anything: a run then reaches
    /// that closer, and the tokens up to it are skipped. An opener with no closer delimits
    /// nothing, so nothing is skipped; its closer is missing, and the construct around it
    /// recovers from the tokens left.
    /// </summary>
    private ErrorNode? SkipToCloser(Token opener)
    {
        if (opener.IsMissing || !_pairedOpeners.Contains(opener.Span.Start) || IsAtEndOrAwaitedCloser)
            return null;

        var skipped = SkipToErrorNode(static _ => false, DiagnosticDescriptors.Parser.UnexpectedToken, DescribeCurrent());
        Debug.Assert(Current.Kind == CloserOf(opener.Kind), "A paired opener's run ends at its closer.");
        return skipped;
    }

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
        IsAtEndOrAwaitedCloser || isInRecoverySet(this);

    /// <summary>
    /// True at the end of the file or at a closer an open delimiter awaits, where every
    /// parse loop and skipped run stops.
    /// </summary>
    private bool IsAtEndOrAwaitedCloser => IsAtEnd || IsAtAwaitedCloser();

    /// <summary>
    /// True if the current token is a closer an open delimiter awaits.
    /// </summary>
    private bool IsAtAwaitedCloser() => IsAwaited(Current.Kind);

    /// <summary>
    /// True if an open delimiter awaits the closer <paramref name="kind"/>. A string or an
    /// interpolation is a closed world: a delimiter opened outside it is not awaited inside.
    /// </summary>
    private bool IsAwaited(TokenKind kind)
    {
        for (var i = _awaitedClosers.Count - 1; i >= 0; i--)
        {
            if (_awaitedClosers[i] == kind)
                return true;
            if (_awaitedClosers[i] is TokenKind.StringEnd or TokenKind.InterpolationEnd)
                return false;
        }

        return false;
    }

    /// <summary>
    /// True if <paramref name="kind"/> closes a delimiter.
    /// </summary>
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
            else if (IsCloser(kind) && IsAwaited(kind))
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

        return [.. CollectionsMarshal.AsSpan(_tokens)[start.._position]];
    }

    /// <summary>
    /// Pairs the source's delimiters: a closer pairs with the innermost open opener of its
    /// kind, closing the openers inside it, which then have no closer. A string or an
    /// interpolation is a closed world, as the lexer nests them: a closer inside one pairs
    /// only with an opener inside it. Records the start of
    /// each opener that has one in <see cref="_pairedOpeners"/>. A run reaches an opener's
    /// closer exactly when the opener is paired: an awaited closer before it would have
    /// paired with the opener itself or closed it.
    /// </summary>
    private void PairDelimiters()
    {
        // The open openers, innermost last, and for each closer kind the indices in 'open'
        // of the openers awaiting it, so a closer finds its opener without a scan.
        var open = new List<(TokenKind Closer, int Start)>();
        var awaiting = new Dictionary<TokenKind, Stack<int>>();
        foreach (var token in _tokens)
        {
            if (CloserOf(token.Kind) is { } closer)
            {
                open.Add((closer, token.Span.Start));
                (CollectionsMarshal.GetValueRefOrAddDefault(awaiting, closer, out _) ??= []).Push(open.Count - 1);
            }
            else if (IsCloser(token.Kind) && awaiting.TryGetValue(token.Kind, out var indices)
                && indices.TryPeek(out var at) && at >= InnermostOf(TokenKind.StringEnd) && at >= InnermostOf(TokenKind.InterpolationEnd))
            {
                indices.Pop();
                _pairedOpeners.Add(open[at].Start);
                for (var inner = open.Count - 1; inner > at; inner--)
                    awaiting[open[inner].Closer].Pop();
                open.RemoveRange(at, open.Count - at);
            }
        }

        int InnermostOf(TokenKind closer) =>
            awaiting.TryGetValue(closer, out var indices) && indices.TryPeek(out var index) ? index : -1;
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
