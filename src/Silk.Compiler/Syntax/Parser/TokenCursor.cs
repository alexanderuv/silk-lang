using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The tokens of a file and the position in them. Looking ahead takes an offset from the current token and never moves the
/// position. Only <see cref="Advance"/> and <see cref="AdvancePastBrackets"/> move it on, and only <see cref="ReturnTo"/> moves it back.
/// </summary>
/// <param name="tokens">The tokens, of which the last one is the end of the file.</param>
internal sealed class TokenCursor(ImmutableArray<Token> tokens)
{
    private readonly ImmutableArray<Token> _tokens = tokens;

    /// <summary>
    /// Which brackets of the file close which. Only a <c>when</c> or an error asks for it.
    /// </summary>
    private BracketPairs Brackets => field ??= new BracketPairs(_tokens);

    /// <summary>
    /// Gets the position of the current token.
    /// </summary>
    public int Position { get; private set; }

    /// <summary>
    /// Gets the current token.
    /// </summary>
    public Token Current => _tokens[Position];

    /// <summary>
    /// Gets whether the current token is the end of the file.
    /// </summary>
    public bool IsAtEnd => Current.Kind == TokenKind.EndOfFile;

    /// <summary>
    /// Gets the number of brackets, braces, strings and interpolations open before the current token.
    /// </summary>
    public int BracketDepth => Brackets.DepthAt(Position);

    /// <summary>
    /// Gets whether a <c>{</c> of the file is not closed, or a <c>}</c> closes nothing.
    /// </summary>
    public bool HasUnmatchedBrace => Brackets.HasUnmatchedBrace;

    /// <summary>
    /// Gets the token <paramref name="offset"/> places after the current one. The end of the file is before the first token and after
    /// the last one.
    /// </summary>
    public Token Peek(int offset)
    {
        var index = Position + offset;
        return index < 0
            ? new Token(TokenKind.EndOfFile, new TextSpan(0, 0), null, [], [])
            : _tokens[Math.Min(index, _tokens.Length - 1)];
    }

    /// <summary>
    /// Gets the offset after the token <paramref name="offset"/> places after the current one, or after its closer if it is a
    /// bracket that is closed. Nothing is after the end of the file.
    /// </summary>
    public int PeekPastBrackets(int offset) => Math.Min(Brackets.After(Position + offset), _tokens.Length - 1) - Position;

    /// <summary>
    /// Moves past the current token, unless it is the end of the file, and returns it.
    /// </summary>
    public Token Advance()
    {
        var token = Current;
        if (token.Kind != TokenKind.EndOfFile)
            Position++;
        return token;
    }

    /// <summary>
    /// Moves past the current token, or past its closer if it is a bracket that is closed.
    /// </summary>
    public void AdvancePastBrackets() => Position += PeekPastBrackets(0);

    /// <summary>
    /// Goes back to <paramref name="position"/>, where the cursor was before.
    /// </summary>
    public void ReturnTo(int position)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, Position);
        Position = position;
    }

    /// <summary>
    /// Gets whether there is a newline between the token <paramref name="offset"/> places after
    /// the current one and the token before it.
    /// </summary>
    public bool IsAtStartOfLine(int offset) => Peek(offset - 1).IsLastOnLineBefore(Peek(offset));

    /// <summary>
    /// Gets whether the token <paramref name="offset"/> places after the current one is written
    /// against the token before it, with no whitespace or comment between them.
    /// </summary>
    public bool IsAttachedToPrevious(int offset) => Position + offset > 0 && Peek(offset - 1).IsJoinedTo(Peek(offset));

    /// <summary>
    /// Gets whether the tokens from the one <paramref name="offset"/> places after the current
    /// one spell <paramref name="kinds"/> and are written against each other, so they form
    /// one multi-token operator.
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

    /// <summary>
    /// Gets the tokens from the one at <paramref name="start"/> up to the current one, which is not one of them.
    /// </summary>
    public ImmutableArray<Token> TokensFrom(int start) => _tokens[start..Position];

    /// <summary>
    /// Gets the span of <see cref="TokensFrom"/>, or an empty span at the current token when there are none.
    /// </summary>
    public TextSpan SpanFrom(int start) => Position > start
        ? TextSpan.FromBounds(_tokens[start].Span.Start, _tokens[Position - 1].Span.End)
        : new TextSpan(Current.Span.Start, 0);
}
