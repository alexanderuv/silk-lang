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
    private bool CheckSequence(params ReadOnlySpan<TokenKind> kinds)
    {
        for (var i = 0; i < kinds.Length; i++)
        {
            if (Peek(i).Kind != kinds[i] || (i > 0 && !Peek(i - 1).IsJoinedTo(Peek(i))))
                return false;
        }
        return true;
    }

    private Token Expect(TokenKind kind)
    {
        if (Check(kind))
            return Advance();

        throw Error(DiagnosticDescriptors.Parser.ExpectedToken, TokenSpelling.Of(kind), DescribeCurrent());
    }

    private Token Expect(TokenKind kind, DiagnosticDescriptor descriptor, params ReadOnlySpan<object> args)
    {
        if (Check(kind))
            return Advance();

        throw Error(descriptor, args);
    }

    /// <summary>
    /// Expects <paramref name="kind"/> to follow <paramref name="construct"/>, reporting
    /// <see cref="DiagnosticDescriptors.Parser.ExpectedTokenAfter"/> with the token's spelling otherwise.
    /// </summary>
    private Token ExpectAfter(TokenKind kind, string construct)
    {
        if (Check(kind))
            return Advance();

        throw Error(DiagnosticDescriptors.Parser.ExpectedTokenAfter, TokenSpelling.Of(kind), construct);
    }

    /// <summary>
    /// Whether the body a <c>{</c> opened ends at the current token: at a <c>}</c>, at the
    /// end of the interpolation the body is in, or at the end of the file.
    /// </summary>
    private bool IsAtBodyEnd => IsAtEnd || Current.Kind is TokenKind.CloseBrace or TokenKind.InterpolationEnd;

    /// <summary>
    /// Expects the <c>}</c> that closes a body. An interpolation ends before a <c>}</c>
    /// opened inside it only where the lexer cut off its string, which it reported there, so
    /// the missing <c>}</c> abandons the construct with no error of its own. Elsewhere it is
    /// reported, as missing after <paramref name="construct"/> when that is given.
    /// </summary>
    private Token ExpectCloseBrace(string? construct = null)
    {
        if (Check(TokenKind.InterpolationEnd))
        {
            Debug.Assert(Current.Span.Length == 0, "A written '}' closed an interpolation with a body open in it.");
            _lastErrorStart = Current.Span.Start;
        }

        return construct is null ? Expect(TokenKind.CloseBrace) : ExpectAfter(TokenKind.CloseBrace, construct);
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

        throw Error(descriptor, args);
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
