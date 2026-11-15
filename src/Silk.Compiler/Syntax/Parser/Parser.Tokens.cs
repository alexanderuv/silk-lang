using System.Collections.Immutable;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

internal sealed partial class Parser
{
    private Token Current => Peek(0);
    private bool IsAtEnd => Current.Kind == TokenKind.EndOfFile;

    private Token Peek(int offset)
    {
        var index = _position + offset;
        if (index < 0 || _tokens.Count == 0)
            return new Token(TokenKind.EndOfFile, new TextSpan(0, 0), null, [], []);
        if (index >= _tokens.Count)
            return _tokens[^1]; // Return EOF
        return _tokens[index];
    }

    private Token Advance()
    {
        var token = Current;
        if (!IsAtEnd)
        {
            _position++;
            TrackDelimiter(token.Kind);
        }
        return token;
    }

    private bool Check(TokenKind kind) => Current.Kind == kind;

    /// <summary>
    /// True if there is a newline between the previous token and the current one.
    /// The lexer puts EndOfLine into the TRAILING trivia of the preceding token
    /// (it breaks at the first newline), and any extra newlines spill into the
    /// LEADING trivia of the next token, so we must check both sides.
    /// </summary>
    private bool IsAtStartOfLine()
    {
        foreach (var trivia in Current.LeadingTrivia)
        {
            if (trivia.Kind == SyntaxTriviaKind.EndOfLine)
                return true;
        }
        if (_position > 0)
        {
            foreach (var trivia in _tokens[_position - 1].TrailingTrivia)
            {
                if (trivia.Kind == SyntaxTriviaKind.EndOfLine)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// True if the current token acts as a soft statement terminator: it begins a
    /// new line and the surrounding expression context does not suppress the rule
    /// (e.g. inside <c>(</c> or <c>[</c> so multi-line argument lists / array
    /// literals work).
    /// </summary>
    private bool CurrentIsSoftTerminator(in ExpressionContext ctx) =>
        !ctx.IsSoftTerminatorSuppressed && IsAtStartOfLine();

    /// <summary>
    /// True if the current token is written against the previous one, with no
    /// whitespace or comment between them.
    /// </summary>
    private bool IsAttachedToPrevious() =>
        _position > 0 && _tokens[_position - 1].IsJoinedTo(Current);

    /// <summary>
    /// True if the tokens from the current one spell <paramref name="kinds"/> and are
    /// written against each other, so they form one multi-token operator.
    /// </summary>
    private bool CheckSequence(params ReadOnlySpan<TokenKind> kinds) => CheckSequenceAt(0, kinds);

    /// <summary>
    /// True if the tokens from <paramref name="offset"/> past the current one spell
    /// <paramref name="kinds"/> and are written against each other.
    /// </summary>
    private bool CheckSequenceAt(int offset, ReadOnlySpan<TokenKind> kinds)
    {
        for (var i = 0; i < kinds.Length; i++)
        {
            if (Peek(offset + i).Kind != kinds[i] || (i > 0 && !Peek(offset + i - 1).IsJoinedTo(Peek(offset + i))))
                return false;
        }
        return true;
    }

    private bool Match(TokenKind kind)
    {
        if (Check(kind))
        {
            Advance();
            return true;
        }
        return false;
    }

    private Token Expect(TokenKind kind)
    {
        if (Check(kind))
            return TakeExpected(kind);

        return MissingToken(kind, DiagnosticDescriptors.Parser.ExpectedToken, TokenSpelling.Of(kind), DescribeCurrent());
    }

    private Token Expect(TokenKind kind, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (Check(kind))
            return TakeExpected(kind);

        return MissingToken(kind, descriptor, args);
    }

    /// <summary>
    /// Consumes the expected token at the current position. When it is a closer, it ends the
    /// delimiter that awaits it along with any left open inside it, and only that one.
    /// </summary>
    private Token TakeExpected(TokenKind kind)
    {
        if (!IsClosingDelimiter(kind))
            return Advance();

        var token = Current;
        CloseDelimiter(kind);
        _position++;
        return token;
    }

    /// <summary>
    /// Expects <paramref name="kind"/> to follow <paramref name="construct"/>, reporting
    /// <see cref="DiagnosticDescriptors.Parser.ExpectedTokenAfter"/> with the token's spelling otherwise.
    /// </summary>
    private Token ExpectAfter(TokenKind kind, string construct)
    {
        if (Check(kind))
            return TakeExpected(kind);

        return MissingToken(kind, DiagnosticDescriptors.Parser.ExpectedTokenAfter, TokenSpelling.Of(kind), construct);
    }

    /// <summary>
    /// The end of the last consumed token, where a token the source lacks belongs.
    /// </summary>
    private int PreviousTokenEnd => _position > 0 ? _tokens[_position - 1].Span.End : Current.Span.Start;

    /// <summary>
    /// Reports a token the source lacks where it belongs, at the end of the previous token,
    /// and returns a zero-width <see cref="Token.IsMissing"/> token of <paramref name="kind"/> there.
    /// It is not reported when the current token already has an error, which then stands
    /// for both, except for a closer missing at the end of the file: each delimiter left
    /// open there is its own error. A missing closer ends the delimiter that awaited it.
    /// </summary>
    private Token MissingToken(TokenKind kind, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        ReportMissing(kind, descriptor, args);
        return UnreportedMissingToken(kind);
    }

    /// <summary>
    /// Reports a token of <paramref name="kind"/> missing at the end of the previous token,
    /// under the rules of <see cref="MissingToken"/>, without ending any delimiter.
    /// </summary>
    private void ReportMissing(TokenKind kind, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (!IsReportedAt(_position) || IsAtEnd && IsClosingDelimiter(kind))
            ReportAt(descriptor, new TextSpan(PreviousTokenEnd, 0), args);
    }

    /// <summary>
    /// Expects the closer <paramref name="kind"/> of the delimiter <paramref name="opener"/>
    /// opened, reporting it with <see cref="DiagnosticDescriptors.Parser.ExpectedTokenAfter"/>
    /// after <paramref name="construct"/> when given, and with
    /// <see cref="DiagnosticDescriptors.Parser.ExpectedToken"/> otherwise. When the opener is
    /// missing, the construct opened no delimiter, so its closer, real or missing, ends none:
    /// an enclosing delimiter that awaits the same closer stays open.
    /// </summary>
    private Token ExpectClosing(Token opener, TokenKind kind, string? construct = null)
    {
        if (!opener.IsMissing)
            return construct is null ? Expect(kind) : ExpectAfter(kind, construct);
        if (Check(kind))
        {
            // Consumed without tracking, so it ends no delimiter, not even an innermost one
            // of the same kind.
            var closer = Current;
            _position++;
            return closer;
        }

        // No delimiter was left open, so the end-of-file exception of ReportMissing does not
        // apply: a token that already has an error, the missing opener's included, stands for this.
        if (!IsReportedAt(_position))
        {
            var missing = new TextSpan(PreviousTokenEnd, 0);
            if (construct is null)
                ReportAt(DiagnosticDescriptors.Parser.ExpectedToken, missing, TokenSpelling.Of(kind), DescribeCurrent());
            else
                ReportAt(DiagnosticDescriptors.Parser.ExpectedTokenAfter, missing, TokenSpelling.Of(kind), construct);
        }
        return Token.Missing(kind, PreviousTokenEnd);
    }

    /// <summary>
    /// True if the body after <paramref name="openBrace"/> is not parsed: its <c>{</c> is missing
    /// and nothing follows it, the file ending or a closer an enclosing construct awaits coming
    /// next, so a body would only take that closer. Otherwise the body, likely written with its
    /// own <c>}</c>, is parsed through that <c>}</c>, or up to a closer an enclosing construct
    /// awaits (see <see cref="EndsBodyWithoutOpenBrace"/>).
    /// </summary>
    private bool SkipsBody(Token openBrace) => openBrace.IsMissing && (IsAtEnd || IsAtAwaitedCloser());

    /// <summary>
    /// True if a body after <paramref name="openBrace"/> ends at the current token because its
    /// <c>{</c> is missing and the token is a closer an enclosing construct awaits. A missing
    /// <c>{</c> opened no delimiter, so the body has no claim on that closer.
    /// </summary>
    private bool EndsBodyWithoutOpenBrace(Token openBrace) => openBrace.IsMissing && IsAtAwaitedCloser();

    /// <summary>
    /// True if a body after <paramref name="openBrace"/> ends at the current token: its
    /// <c>}</c>, the end of the file, or, when its <c>{</c> is missing, a closer an enclosing
    /// construct awaits.
    /// </summary>
    private bool IsAtBodyEnd(Token openBrace) =>
        Check(TokenKind.CloseBrace) || IsAtEnd || EndsBodyWithoutOpenBrace(openBrace);

    /// <summary>
    /// Takes the <c>}</c> of a parsed body after <paramref name="openBrace"/>, reporting it after
    /// <paramref name="construct"/> when given. A body whose <c>{</c> is missing ends no
    /// delimiter with its <c>}</c>; where it ends at another closer an enclosing construct
    /// awaits, its <c>}</c> is missing too and the missing <c>{</c> stands for both.
    /// </summary>
    private Token ExpectBodyCloseBrace(Token openBrace, string? construct = null) =>
        !Check(TokenKind.CloseBrace) && EndsBodyWithoutOpenBrace(openBrace)
            ? Token.Missing(TokenKind.CloseBrace, PreviousTokenEnd)
            : ExpectClosing(openBrace, TokenKind.CloseBrace, construct);

    /// <summary>
    /// The closing brace of a body that <see cref="SkipsBody"/> leaves unparsed: a missing token
    /// right after the missing <c>{</c>, reported with it and ending no delimiter.
    /// </summary>
    private static Token MissingBodyCloseBrace(Token openBrace) => Token.Missing(TokenKind.CloseBrace, openBrace.Span.End);

    /// <summary>
    /// Returns a zero-width <see cref="Token.IsMissing"/> token of <paramref name="kind"/> at the
    /// end of the previous token, for a token whose absence is reported elsewhere. A missing
    /// closer ends the delimiter that awaited it.
    /// </summary>
    private Token UnreportedMissingToken(TokenKind kind)
    {
        CloseDelimiter(kind);
        return Token.Missing(kind, PreviousTokenEnd);
    }

    /// <summary>
    /// Describes the current token for a diagnostic, as
    /// <see cref="TokenSpelling.Of(Token, Text.SourceText)"/> spells a found token.
    /// </summary>
    private string DescribeCurrent() => TokenSpelling.Of(Current, _lexer.Source);

    /// <summary>
    /// Checks if the current token can be used as a name (identifier or contextual keyword).
    /// Keywords are valid as member names after '.'.
    /// </summary>
    private bool IsNameToken() => Current.Kind == TokenKind.Identifier || IsKeywordKind(Current.Kind);

    /// <summary>
    /// Whether a token kind is a hard or soft keyword.
    /// </summary>
    private static bool IsKeywordKind(TokenKind kind) =>
        kind is (>= TokenKind.AbstractKeyword and <= TokenKind.WhileKeyword) // hard keywords
            or (>= TokenKind.ByKeyword and <= TokenKind.VarargKeyword);     // soft keywords

    /// <summary>
    /// Expects a name token (identifier or keyword) for use as a member name.
    /// </summary>
    private Token ExpectName(DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (IsNameToken())
            return Advance();

        return MissingToken(TokenKind.Identifier, descriptor, args);
    }

    private SeparatedList<T> ParseSeparatedList<T>(
        Func<T> parseItem,
        TokenKind separator,
        params ReadOnlySpan<TokenKind> endTokens)
        where T : SyntaxNode
    {
        if (endTokens.Contains(Current.Kind))
            return SeparatedList<T>.Empty;

        var items = ImmutableArray.CreateBuilder<T>();
        var separators = ImmutableArray.CreateBuilder<Token>();

        items.Add(parseItem());

        while (Check(separator))
        {
            separators.Add(Advance());
            if (endTokens.Contains(Current.Kind))
                break;
            items.Add(parseItem());
        }

        return new SeparatedList<T>(items.ToImmutable(), separators.ToImmutable());
    }
}
