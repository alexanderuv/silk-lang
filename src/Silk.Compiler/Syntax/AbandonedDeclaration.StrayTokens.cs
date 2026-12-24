using System.Collections.Immutable;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <content>
/// Finds the names of a declaration that has other tokens where its name is due, and those of a list, as in
/// <c>let X, Y: Int</c>.
/// </content>
internal readonly partial record struct AbandonedDeclaration
{
    /// <summary>
    /// The first name after tokens that cannot start one.
    /// </summary>
    /// <param name="Keyword">The index of the declaration's keyword, the last one before the name.</param>
    /// <param name="Name">The index of the name, which may be that of a literal, such as <c>"Size"</c>.</param>
    /// <param name="IsAfterColon">Whether a <c>:</c> comes before the name, which is then more likely a type.</param>
    /// <param name="IsInPattern">Whether the name is in brackets, as in <c>let (P, Q) = 5</c>.</param>
    private readonly record struct NameAfterStrayTokens(int Keyword, int Name, bool IsAfterColon, bool IsInPattern);

    /// <summary>
    /// What <see cref="AddListedNames"/> is at in a list of variables.
    /// </summary>
    private enum ListPart
    {
        /// <summary>After a <c>,</c>, where the next name is due.</summary>
        NameDue,

        /// <summary>After a name, where the rest of its type or another name may follow.</summary>
        Name,

        /// <summary>After the <c>:</c> or the <c>by</c> that follows a name.</summary>
        Type,

        /// <summary>After the <c>=</c>.</summary>
        Value,
    }

    /// <summary>
    /// Finds the name of the declaration whose keyword is at <paramref name="keyword"/>, from
    /// <paramref name="start"/> up to the end of the line, the value or the body. Everything that cannot start a
    /// name is passed over: invalid characters, operators, numbers and other keywords. Brackets are passed over
    /// whole when a name follows them, as the receiver in <c>func (a: A) F()</c>. After a <c>let</c> or
    /// <c>var</c>, any others hold its names, as in <c>let (P, Q) = 5</c>.
    /// </summary>
    /// <returns>The name, or <see langword="null"/> when there is none.</returns>
    private static NameAfterStrayTokens? FindNameAfterStrayTokens(ReadOnlySpan<Token> tokens, int keyword, int start)
    {
        var line = tokens[..EndOfLine(tokens, start)];
        var (isAfterColon, isInPattern) = (false, false);

        // Brackets inside others that hold the names, or that do not close, are not looked past, so that the time
        // stays linear.
        var isInBrackets = false;
        for (var i = start; i < line.Length; i++)
        {
            var kind = line[i].Kind;
            var isVariable = line[keyword].Kind is TokenKind.LetKeyword or TokenKind.VarKeyword;
            if (Parser.IsIdentifier(kind))
                return new NameAfterStrayTokens(keyword, i, isAfterColon, isInPattern);
            if (NameInLiteral(line, i) is { } literal)
                return new NameAfterStrayTokens(keyword, literal, isAfterColon, isInPattern);

            if (Parser.IsDeclarationKeyword(kind))
            {
                if (!isInBrackets)
                    keyword = i;
                else if (!isVariable)
                    return null;
            }
            else if (kind == TokenKind.Colon)
            {
                // After the ':' of a type come its base types.
                if (!isVariable && line[keyword].Kind != TokenKind.FuncKeyword)
                    return null;
                isAfterColon = true;
            }
            else if (kind is TokenKind.Equals or TokenKind.CloseBrace)
            {
                return null;
            }
            else if (IsOpener(kind))
            {
                var past = isInBrackets ? null : PastBrackets(line, i);
                if (kind == TokenKind.OpenBrace && !isInPattern
                    && !(isVariable && past < line.Length && line[past.Value].Kind == TokenKind.Equals))
                    return null; // It is the body.

                var mayHoldNames = isVariable && kind is TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.OpenBrace;
                if (past is { } next && (!mayHoldNames || IsNameAt(line, next)))
                {
                    i = next - 1;
                    continue;
                }

                isInBrackets = true;
                isInPattern |= mayHoldNames;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the names after a row of names that ends with the one at <paramref name="last"/>, when a <c>*</c>, a
    /// <c>&amp;</c>, an invalid character or a literal follows the row on its line, as in <c>let Int* X</c>,
    /// <c>let static $X</c> or <c>func extern "C" F()</c>. The names of the row may then be a type, or words that
    /// Silk does not have. Other operators more likely belong to a value whose <c>=</c> is missing.
    /// </summary>
    /// <returns>The indexes of the names, or <see langword="null"/> when there are none.</returns>
    private static List<int>? RowAfterStrayToken(ReadOnlySpan<Token> tokens, int keyword, int last)
    {
        var line = tokens[..EndOfLine(tokens, last)];
        if (PastType(line, last) is not { } stray || stray >= line.Length
            || line[stray].Kind is not (TokenKind.Star or TokenKind.Ampersand or TokenKind.Invalid
                or (>= TokenKind.IntegerLiteral and <= TokenKind.StringStart))
            || FindNameAfterStrayTokens(line, keyword, stray) is not { IsAfterColon: false, IsInPattern: false } found
            || found.Keyword != keyword)
            return null;

        // A literal with no name after it is a value.
        var row = Row(line, found.Name);
        return Parser.IsIdentifier(line[row[^1]].Kind) ? row : null;
    }

    /// <summary>
    /// Adds to <paramref name="names"/> the names after each <c>,</c> in a list of variables, as <c>Y</c> in
    /// <c>let X, Y: Int</c>, <c>let X = 1, Y = 2</c> or <c>let (X, Y) = 5</c>. Those that follow each other, as in
    /// <c>let Int X, Int Y</c>, make a row.
    /// </summary>
    /// <param name="line">The tokens up to the end of the list's line.</param>
    /// <param name="start">The index of the token after the first name.</param>
    /// <param name="names">The names, which already have those of the first variable.</param>
    /// <returns>Whether each variable, the first one included, has a <c>=</c> of its own.</returns>
    private static bool AddListedNames(ReadOnlySpan<Token> line, int start, ImmutableArray<RowName>.Builder names)
    {
        var part = ListPart.Type; // Any other names of the first variable are already known.
        var (haveValues, mayHaveTypeArguments) = (true, true);
        for (var i = start; i < line.Length; i++)
        {
            var kind = line[i].Kind;
            if (kind == TokenKind.Comma)
            {
                haveValues &= part == ListPart.Value;
                part = ListPart.NameDue;
            }
            else if (kind == TokenKind.Equals)
            {
                part = ListPart.Value;
            }
            else if (part is ListPart.NameDue or ListPart.Name
                && (kind == TokenKind.Colon || (part == ListPart.Name && StartsDelegation(line, i))))
            {
                part = ListPart.Type;
            }
            else if (kind == TokenKind.LessThan)
            {
                // In a value it may be a comparison. Only the first one that closes nowhere is looked past, so that
                // the time stays linear.
                if (mayHaveTypeArguments && PastTypeArguments(line, i) is { } end)
                    i = end - 1;
                else if (part != ListPart.Value)
                    break;
                else
                    mayHaveTypeArguments = false;
            }
            else if (part == ListPart.NameDue && NameInLiteral(line, i) is { } literal)
            {
                names.Add(new RowName(NameToken(line[literal]), StartsRow: true));
                (part, i) = (ListPart.Name, literal);
            }
            else if (IsOpener(kind) && !(part == ListPart.NameDue && kind is TokenKind.OpenParen or TokenKind.OpenBracket))
            {
                if (PastBrackets(line, i) is not { } end)
                    break;
                i = end - 1;
            }
            else if (part is ListPart.NameDue or ListPart.Name && Parser.IsIdentifier(kind))
            {
                names.Add(new RowName(line[i], StartsRow: part == ListPart.NameDue));
                part = ListPart.Name;
            }
        }

        return haveValues && part == ListPart.Value;
    }

    /// <summary>
    /// Gets the index of the token that has the name in the literal at <paramref name="index"/>: a character, or a
    /// string that is nothing but one text or one <c>$name</c>. It is <see langword="null"/> for anything else.
    /// </summary>
    private static int? NameInLiteral(ReadOnlySpan<Token> tokens, int index) => tokens[index].Kind switch
    {
        TokenKind.CharacterLiteral when tokens[index].Value is char character && char.IsLetter(character) => index,
        TokenKind.RawStringLiteral => index,
        TokenKind.StringStart when index + 2 < tokens.Length && tokens[index + 2].Kind == TokenKind.StringEnd => index + 1,
        _ => null,
    };

    /// <summary>
    /// Gets <paramref name="token"/> as the token of a name, whose value is a string.
    /// </summary>
    private static Token NameToken(Token token)
        => token.Value is char character
            ? new Token(TokenKind.Identifier, token.Span, character.ToString(), token.LeadingTrivia, token.TrailingTrivia)
            : token;

    private static bool IsNameAt(ReadOnlySpan<Token> tokens, int index)
        => index < tokens.Length && Parser.IsIdentifier(tokens[index].Kind) && !StartsDelegation(tokens, index);

    private static bool IsOpener(TokenKind kind) => kind == TokenKind.LessThan || Parser.CloserOf(kind) is not null;

    /// <summary>
    /// Gets the index after the token that closes the bracket, <c>&lt;</c> or string that starts at
    /// <paramref name="start"/>, or <see langword="null"/> when it does not close. A closer of another kind is a
    /// stray, and so is the <c>></c> of a <c>-></c>. Inside other brackets, a <c>&lt;</c> opens nothing.
    /// </summary>
    private static int? PastBrackets(ReadOnlySpan<Token> tokens, int start)
    {
        Stack<TokenKind> closers = [];
        for (var i = start; i < tokens.Length; i++)
        {
            var kind = tokens[i].Kind;
            if (Parser.CloserOf(kind) is { } closer)
            {
                closers.Push(closer);
            }
            else if (kind == TokenKind.LessThan && (i == start || closers.Peek() == TokenKind.GreaterThan))
            {
                closers.Push(TokenKind.GreaterThan);
            }
            else if (kind == closers.Peek() && !(kind == TokenKind.GreaterThan && tokens[i - 1].Kind == TokenKind.Minus))
            {
                closers.Pop();
                if (closers.Count == 0)
                    return i + 1;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the index after the last token on the line of the one at <paramref name="index"/>, or that of a
    /// <c>;</c> before it.
    /// </summary>
    private static int EndOfLine(ReadOnlySpan<Token> tokens, int index)
    {
        var end = index;
        while (end < tokens.Length && tokens[end].Kind != TokenKind.Semicolon
            && (end == index || !tokens[end - 1].IsLastOnLineBefore(tokens[end])))
            end++;
        return end;
    }

    /// <summary>
    /// Gets whether the token at <paramref name="index"/>, right after a declaration's keyword, is a keyword used
    /// as the name, as in <c>let class: Int</c>: it is the last token on its line, or has after it what follows a
    /// name. After a modifier, a <c>(</c> or <c>&lt;</c> does not show it, because the name may come later, as in
    /// <c>let private (P, Q) = 5</c>.
    /// </summary>
    private static bool IsKeywordAsName(ReadOnlySpan<Token> tokens, int index)
        => index < tokens.Length
            && Parser.IsHardKeyword(tokens[index].Kind)
            && (index + 1 == tokens.Length
                || tokens[index].IsLastOnLineBefore(tokens[index + 1])
                || StartsDelegation(tokens, index + 1)
                || tokens[index + 1].Kind switch
                {
                    TokenKind.Colon or TokenKind.Equals or TokenKind.OpenBrace or TokenKind.Comma or TokenKind.Semicolon => true,
                    TokenKind.OpenParen or TokenKind.LessThan => !Parser.IsModifier(tokens[index].Kind),
                    _ => false,
                });
}
