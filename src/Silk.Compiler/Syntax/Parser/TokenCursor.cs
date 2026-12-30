using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>The tokens of a file and the position in them. Looking ahead never moves the position.</summary>
internal sealed class TokenCursor(ImmutableArray<Token> tokens)
{
    private readonly ImmutableArray<Token> _tokens = tokens;

    /// <summary>
    /// Which brackets close which. Found on first use, because only a <c>when</c> or an error needs it.
    /// </summary>
    private BracketPairs Brackets => field ??= new BracketPairs(_tokens);

    public int Position { get; private set; }

    public Token Current => _tokens[Position];

    public bool IsAtEnd => Current.Kind == TokenKind.EndOfFile;

    /// <summary>Gets how many brackets, braces, strings and interpolations are open before the current token.</summary>
    public int BracketDepth => Brackets.DepthAt(Position);

    public bool HasUnmatchedBrace => Brackets.HasUnmatchedBrace;

    /// <summary>
    /// Gets the token <paramref name="offset"/> places after the current one, or the end of the file if none is there.
    /// </summary>
    public Token Peek(int offset)
    {
        var index = Position + offset;
        return index < 0
            ? new Token(TokenKind.EndOfFile, new TextSpan(0, 0), null, [], [])
            : _tokens[Math.Min(index, _tokens.Length - 1)];
    }

    /// <summary>Gets the offset after the token, or after its closer if it is a bracket that is closed.</summary>
    public int PeekPastBrackets(int offset) => Math.Min(Brackets.After(Position + offset), _tokens.Length - 1) - Position;

    /// <summary>Returns the current token and moves past it, but never past the end of the file.</summary>
    public Token Advance()
    {
        var token = Current;
        if (token.Kind != TokenKind.EndOfFile)
            Position++;
        return token;
    }

    public void AdvancePastBrackets() => Position += PeekPastBrackets(0);

    public void ReturnTo(int position)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, Position);
        Position = position;
    }

    /// <summary>Gets whether there is a newline before the token.</summary>
    public bool IsAtStartOfLine(int offset) => Peek(offset - 1).IsLastOnLineBefore(Peek(offset));

    /// <summary>
    /// Gets whether nothing is between the token and the one before it, not even whitespace or a comment.
    /// </summary>
    public bool IsAttachedToPrevious(int offset) => Position + offset > 0 && Peek(offset - 1).IsJoinedTo(Peek(offset));

    /// <summary>
    /// Gets whether these tokens are here, each written against the next, so that they are one operator.
    /// </summary>
    public bool IsAtSequence(ReadOnlySpan<TokenKind> kinds, int offset = 0)
    {
        for (var i = 0; i < kinds.Length; i++)
        {
            if (Peek(offset + i).Kind != kinds[i] || (i > 0 && !IsAttachedToPrevious(offset + i)))
                return false;
        }

        return true;
    }

    /// <summary>Gets the tokens from <paramref name="start"/> up to the current one, without it.</summary>
    public ImmutableArray<Token> TokensFrom(int start) => _tokens[start..Position];

    /// <summary>
    /// Gets the span of the tokens from <paramref name="start"/> up to the current one. Without any, it is empty and at
    /// the current token.
    /// </summary>
    public TextSpan SpanFrom(int start) => Position > start
        ? TextSpan.FromBounds(_tokens[start].Span.Start, _tokens[Position - 1].Span.End)
        : new TextSpan(Current.Span.Start, 0);
}
