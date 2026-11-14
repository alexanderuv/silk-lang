using System.Collections.Immutable;
using System.Diagnostics;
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
            _position++;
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

    private bool CheckSequence(params ReadOnlySpan<TokenKind> kinds)
    {
        for (var i = 0; i < kinds.Length; i++)
        {
            if (Peek(i).Kind != kinds[i])
                return false;
        }
        return true;
    }

    /// <summary>
    /// True if the current token touches the previous one, with no trivia between them.
    /// </summary>
    private bool IsAttachedToPrevious() =>
        _position > 0 && _tokens[_position - 1].Span.End == Current.Span.Start;

    /// <summary>
    /// True if the current token is a <c>?</c> immediately followed, with no trivia
    /// between them, by <paramref name="next"/>: the compound tokens <c>?.</c>,
    /// <c>?[</c> and <c>?:</c> are written without spaces.
    /// </summary>
    private bool IsQuestionAttachedTo(TokenKind next) =>
        CheckSequence(TokenKind.Question, next) && Current.Span.End == Peek(1).Span.Start;

    /// <summary>
    /// True if the current token is a <c>?</c> that is not attached to a following
    /// <c>:</c>, <c>.</c> or <c>[</c>, so it does not spell <c>?:</c>, <c>?.</c> or
    /// <c>?[</c>. Only the token after the <c>?</c> is considered.
    /// </summary>
    private bool IsQuestionNotAttachedToFollowing() =>
        Check(TokenKind.Question)
        && !IsQuestionAttachedTo(TokenKind.Colon)
        && !IsQuestionAttachedTo(TokenKind.Dot)
        && !IsQuestionAttachedTo(TokenKind.OpenBracket);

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
            return Advance();

        ReportError(DiagnosticDescriptors.Parser.ExpectedToken, kind, Current.Kind);
        return Current;
    }

    private Token Expect(TokenKind kind, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (Check(kind))
            return Advance();

        ReportError(descriptor, args);
        return Current;
    }

    /// <summary>
    /// Expects <paramref name="kind"/> to follow <paramref name="construct"/>, reporting
    /// <see cref="DiagnosticDescriptors.Parser.ExpectedTokenAfter"/> with the token's source text otherwise.
    /// </summary>
    private Token ExpectAfter(TokenKind kind, string construct)
    {
        if (Check(kind))
            return Advance();

        ReportError(DiagnosticDescriptors.Parser.ExpectedTokenAfter, TokenText(kind), construct);
        return Current;
    }

    private static string TokenText(TokenKind kind) => kind switch
    {
        TokenKind.Colon => ":",
        TokenKind.OpenParen => "(",
        TokenKind.CloseParen => ")",
        TokenKind.OpenBrace => "{",
        TokenKind.CloseBrace => "}",
        TokenKind.OpenBracket => "[",
        TokenKind.CloseBracket => "]",
        TokenKind.InKeyword => "in",
        TokenKind.WhileKeyword => "while",
        _ => throw new UnreachableException($"No source text is defined for token kind {kind}."),
    };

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

        ReportError(descriptor, args);
        return Current;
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
