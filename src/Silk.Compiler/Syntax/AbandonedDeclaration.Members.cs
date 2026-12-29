using System.Collections.Immutable;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <content>
/// Finds the declarations that are written with a word that Silk does not have, or without a keyword.
/// </content>
internal readonly partial record struct AbandonedDeclaration
{
    /// <summary>
    /// A word that Silk does not have, with parameters after it. They are taken for those of a constructor, so that the syntax error stays the
    /// only one.
    /// </summary>
    public const string ConstructorWord = "constructor";

    /// <summary>
    /// Reads the members or top-level declarations that the <paramref name="tokens"/> of an error node declare: the one that
    /// they start (<see cref="FromErrorNode"/>), and each one without a keyword of Silk (<see cref="WithoutSilkKeyword"/>).
    /// Skipping does not stop at the latter, so an error node may have several, each at the start of a line or after a
    /// <c>;</c>.
    /// </summary>
    /// <param name="tokens">The tokens of the error node.</param>
    /// <param name="isInParameters">Whether they may start among the parameters of a declaration before them.</param>
    public static IEnumerable<AbandonedDeclaration> MembersIn(ImmutableArray<Token> tokens, bool isInParameters)
    {
        var first = FromErrorNode(tokens);
        if (first is { } declaration)
            yield return declaration;

        var ends = EndsOfBrackets(tokens.AsSpan());
        for (var i = 0; i < tokens.Length; i = ends[i] ?? i + 1)
        {
            // The braces of a default value, as in 'a: Int = if b { 1 } else { 2 },', do not end the parameters.
            if (tokens[i].Kind == TokenKind.OpenBrace)
                isInParameters &= ends[i] is { } end && end < tokens.Length
                    && tokens[end].Kind is TokenKind.Comma or TokenKind.ElseKeyword or TokenKind.CatchKeyword or TokenKind.FinallyKeyword;
            else if (tokens[i].Kind == TokenKind.OpenParen && ends[i] is null)
                isInParameters = true;

            var mayStart = i == 0
                ? first is null
                : tokens[i - 1].Kind == TokenKind.Semicolon || tokens[i - 1].IsLastOnLineBefore(tokens[i]);
            if (mayStart && WithoutSilkKeyword(tokens.AsSpan(), i, isClosed: ends[i] is not null) is { } member)
                yield return member with { MayBeParameter = isInParameters };
        }
    }

    /// <summary>
    /// Reads the declaration that the <paramref name="tokens"/> of an abandoned statement start: one of an error node
    /// (<see cref="FromErrorNode"/>), one after words that Silk does not have, as in <c>static let x = 1</c>, or one
    /// without a keyword of Silk (<see cref="WithoutSilkKeyword"/>), as in <c>val x = 1</c>.
    /// </summary>
    public static AbandonedDeclaration? FromStatement(ImmutableArray<Token> tokens)
    {
        if (FromErrorNode(tokens) is { } declaration)
            return declaration;

        for (var i = 1; i < tokens.Length && Parser.IsIdentifier(tokens[i - 1].Kind) && !tokens[i - 1].IsLastOnLineBefore(tokens[i]); i++)
        {
            if (Parser.IsModifier(tokens[i].Kind) || Parser.IsDeclarationKeyword(tokens[i].Kind))
                return From(tokens[i..]);
        }

        // A statement declares no constructor.
        return !tokens.IsEmpty && WithoutSilkKeyword(tokens.AsSpan(), 0, isClosed: false) is { Keyword: not TokenKind.InitKeyword } local ? local : null;
    }

    /// <summary>
    /// Reads the member, top-level declaration or local at <paramref name="start"/> that has neither a keyword of Silk
    /// nor a modifier, or returns <see langword="null"/> when there is none. It has one of these forms:
    /// <list type="bullet">
    /// <item>A word and a name, with a <c>:</c>, <c>(</c>, <c>&lt;</c>, <c>=</c>, <c>{</c> or the end of the line after
    /// them, as in <c>fun F()</c> or <c>val X: Int</c>.</item>
    /// <item>A name with a <c>:</c> after it, as in <c>X: Int</c>.</item>
    /// <item>Parameters, as in <c>(n: Int) { }</c>, or <c>constructor</c> with a <c>(</c> after it. Both are a
    /// constructor. A <c>(</c> that nothing closes is a stray token.</item>
    /// </list>
    /// </summary>
    /// <param name="tokens">The tokens of the error node or statement.</param>
    /// <param name="start">The index of the first token of the declaration.</param>
    /// <param name="isClosed">Whether that token opens a bracket that closes.</param>
    private static AbandonedDeclaration? WithoutSilkKeyword(ReadOnlySpan<Token> tokens, int start, bool isClosed)
    {
        var next = start + 1 < tokens.Length ? tokens[start + 1].Kind : TokenKind.EndOfFile;
        if ((tokens[start].Kind == TokenKind.OpenParen && isClosed) || (next == TokenKind.OpenParen && tokens[start].Value is ConstructorWord))
            return new AbandonedDeclaration(TokenKind.InitKeyword, [], IsAssignable: true);
        if (!Parser.IsIdentifier(tokens[start].Kind) || Parser.IsDeclarationKeyword(tokens[start].Kind))
            return null;

        var row = Row(tokens, start);
        var name = row[^1];
        var isDeclaration = row.Count switch
        {
            1 => next == TokenKind.Colon && HasDeclarationAfterName(tokens, name),
            2 => HasDeclarationAfterName(tokens, name) || EndOfLine(tokens, name) == name + 1,
            _ => false,
        };
        return isDeclaration
            ? new AbandonedDeclaration(
                IsFunctionName(tokens, name) ? TokenKind.FuncKeyword : TokenKind.VarKeyword,
                NamesWithoutKeyword(tokens, row),
                IsAssignable: true)
            : null;
    }
}
