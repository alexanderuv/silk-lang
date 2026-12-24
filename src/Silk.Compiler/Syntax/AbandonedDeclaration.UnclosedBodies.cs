using System.Collections.Immutable;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <content>
/// Finds the declarations in bodies whose <c>}</c> is missing.
/// </content>
internal readonly partial record struct AbandonedDeclaration
{
    /// <summary>
    /// Reads the declarations in each body that <paramref name="tokens"/> open and never close. One of those bodies
    /// lacks its <c>}</c>, so any of the declarations may belong outside it. Those in braces that close are left
    /// out, because they are visible only there.
    /// </summary>
    public static IEnumerable<AbandonedDeclaration> InUnclosedBodies(ImmutableArray<Token> tokens)
    {
        var ends = EndsOfBrackets(tokens.AsSpan());
        var body = 0;
        while (body < tokens.Length && (tokens[body].Kind != TokenKind.OpenBrace || ends[body] is not null))
            body = ends[body] ?? body + 1;

        int? start = null;
        for (var i = body; i < tokens.Length; i = ends[i] ?? i + 1)
        {
            var startsNext = StartsDeclaration(tokens.AsSpan(), i);
            if (!startsNext && !StartsStatement(tokens.AsSpan(), i))
                continue;

            if (start is { } declaration && From(tokens[declaration..i]) is { } found)
                yield return found;
            start = startsNext ? i : null;
        }

        if (start is { } lastStart && From(tokens[lastStart..]) is { } last)
            yield return last;
    }

    /// <summary>
    /// Gets whether the token at <paramref name="index"/>, outside any brackets that close, starts a declaration: it
    /// is the first of its modifiers and keywords, and no member name after a dot, or it starts one without a keyword
    /// (<see cref="StartsWithoutKeyword"/>).
    /// </summary>
    private static bool StartsDeclaration(ReadOnlySpan<Token> tokens, int index)
    {
        if (index == 0 || IsAfterModifierOrKeyword(tokens, index))
            return false;

        var (previous, startsLine) = (tokens[index - 1].Kind, tokens[index - 1].IsLastOnLineBefore(tokens[index]));
        return IsModifierOrKeyword(tokens[index].Kind)
            ? startsLine || previous is not (TokenKind.Dot or TokenKind.QuestionDot)
            : Parser.IsIdentifier(tokens[index].Kind)
                && (startsLine || previous is TokenKind.Semicolon or TokenKind.CloseBrace)
                && StartsWithoutKeyword(tokens, index);
    }

    /// <summary>
    /// Gets whether the token at <paramref name="index"/> may start a statement, which ends the declaration before it: it
    /// is a name or a keyword at the start of a line, but not after the modifiers and keywords of a declaration.
    /// </summary>
    private static bool StartsStatement(ReadOnlySpan<Token> tokens, int index)
        => index > 0
            && tokens[index - 1].IsLastOnLineBefore(tokens[index])
            && !IsAfterModifierOrKeyword(tokens, index)
            && (Parser.IsIdentifier(tokens[index].Kind) || Parser.IsHardKeyword(tokens[index].Kind));

    /// <summary>
    /// Gets whether the token at <paramref name="index"/> goes on with the modifiers and keywords of a declaration
    /// before it. An <c>infix</c> or <c>extension</c> that ends a line is more likely a name.
    /// </summary>
    private static bool IsAfterModifierOrKeyword(ReadOnlySpan<Token> tokens, int index)
        => IsModifierOrKeyword(tokens[index - 1].Kind)
            && !(Parser.IsIdentifier(tokens[index - 1].Kind) && tokens[index - 1].IsLastOnLineBefore(tokens[index]));

    private static bool IsModifierOrKeyword(TokenKind kind) => Parser.IsModifier(kind) || Parser.IsDeclarationKeyword(kind);
}
