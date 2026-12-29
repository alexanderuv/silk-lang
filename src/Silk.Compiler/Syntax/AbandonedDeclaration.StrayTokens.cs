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
    /// The first name after a declaration's keyword.
    /// </summary>
    /// <param name="Keyword">The index of the declaration's keyword, the last one before the name.</param>
    /// <param name="Name">
    /// The index of the name, which may be that of a keyword, as in <c>let class: Int</c>, or of a literal, such as
    /// <c>"Size"</c>.
    /// </param>
    /// <param name="IsAfterColon">
    /// Whether a <c>:</c> or <c>-></c> comes before the name, which is then more likely a type.
    /// </param>
    /// <param name="IsInPattern">Whether the name is in brackets, as in <c>let (P, Q) = 5</c>.</param>
    private readonly record struct FirstName(int Keyword, int Name, bool IsAfterColon = false, bool IsInPattern = false);

    /// <summary>
    /// What <see cref="AddListedNames"/> is at in a list of variables.
    /// </summary>
    private enum ListPart
    {
        /// <summary>After a <c>,</c>, where the next name is due.</summary>
        NameDue,

        /// <summary>After the names of a variable, in its type or in anything else before its <c>=</c>.</summary>
        Rest,

        /// <summary>After the <c>=</c>.</summary>
        Value,
    }

    /// <summary>
    /// Finds the first name after the declaration keyword at <paramref name="keyword"/>. It may come after other
    /// keywords, as in <c>let var X</c>. Without one, a keyword where the name is due, as in <c>let class: Int</c>,
    /// is the name: a member can be used by it. Otherwise it may come after tokens that cannot start a name
    /// (<see cref="FindNameAfterStrayTokens"/>).
    /// </summary>
    /// <returns>The name, or <see langword="null"/> when there is none.</returns>
    private static FirstName? FindFirstName(ReadOnlySpan<Token> tokens, int keyword)
    {
        var last = keyword;
        var start = keyword + 1;
        while (start < tokens.Length && !Parser.IsIdentifier(tokens[start].Kind)
            && (Parser.IsModifier(tokens[start].Kind) || Parser.IsDeclarationKeyword(tokens[start].Kind)))
        {
            if (Parser.IsDeclarationKeyword(tokens[start].Kind))
                last = start;
            start++;
        }

        if (start < tokens.Length && Parser.IsIdentifier(tokens[start].Kind))
            return new FirstName(last, start);
        if (!IsKeywordAsName(tokens, keyword + 1) && FindNameAfterStrayTokens(tokens, last, start) is { } found)
            return found;
        return keyword + 1 < tokens.Length && Parser.IsHardKeyword(tokens[keyword + 1].Kind) ? new FirstName(keyword, keyword + 1) : null;
    }

    /// <summary>
    /// Reads a <c>let</c> or <c>var</c>, which may be a list of variables (<see cref="AddListedNames"/>).
    /// </summary>
    /// <param name="tokens">The tokens of the declaration.</param>
    /// <param name="first">The first name.</param>
    /// <param name="row">The row of names that starts with the first one.</param>
    /// <param name="hasVar">Whether there is a <c>var</c> before the first name.</param>
    private static AbandonedDeclaration OfVariables(ImmutableArray<Token> tokens, FirstName first, List<int> row, bool hasVar)
    {
        var keyword = tokens[first.Keyword].Kind;
        var end = row[^1] + 1;
        if (row.FindIndex(1, index => StartsDelegation(tokens.AsSpan(), index)) is var by and > 0)
        {
            end = row[by];
            row.RemoveRange(by, row.Count - by);
        }

        var names = NamesOf(tokens.AsSpan(), row, mayHaveTypeParameters: false).ToBuilder();
        if (first.IsAfterColon && names is [var only])
        {
            var next = end < tokens.Length ? tokens[end].Kind : TokenKind.EndOfFile;
            if (next is TokenKind.Dot or TokenKind.QuestionDot)
                return new AbandonedDeclaration(keyword, [], IsAssignable: true); // It qualifies a type.
            names[0] = only with { IsAfterColon = next != TokenKind.Colon };
        }

        var rowLength = names.Count;
        var firstDeclared = row[names.TakeWhile(static name => name.IsOnlyType).Count()];
        var (haveValues, hasListedVar) = AddListedNames(tokens.AsSpan()[..EndOfLine(tokens.AsSpan(), end - 1)], end, first.IsInPattern, names);
        var (hasValue, accessorsStart) = ReadAfterName(tokens, firstDeclared);
        if (names.Count == rowLength || first.IsInPattern)
            haveValues = hasValue;
        return new AbandonedDeclaration(
            keyword, names.ToImmutable(), IsAssignable: keyword == TokenKind.VarKeyword || hasVar || hasListedVar || !haveValues)
        {
            AccessorsStart = accessorsStart,
        };
    }

    /// <summary>
    /// Finds the name of the declaration whose keyword is at <paramref name="keyword"/>, from
    /// <paramref name="start"/> up to the end of the line, the value or the body. Everything that cannot start a
    /// name is passed over: invalid characters, operators, numbers and other keywords. Brackets are passed over
    /// whole when a name follows them, as the receiver in <c>func (a: A) F()</c>. After a <c>let</c> or
    /// <c>var</c>, any others hold its names, as in <c>let (P, Q) = 5</c>. A keyword with a <c>(</c> after it, as in
    /// <c>let $set(v)</c>, is where the name is due, and what it holds is no name.
    /// </summary>
    /// <returns>The name, or <see langword="null"/> when there is none.</returns>
    private static FirstName? FindNameAfterStrayTokens(ReadOnlySpan<Token> tokens, int keyword, int start)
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
                return new FirstName(keyword, i, isAfterColon, isInPattern);
            if (NameInLiteral(line, i) is { } literal)
            {
                // 'func "get"()' may be an accessor, as 'func get()'.
                return line[literal].Value is "get" or "set" && IsAt(line, PastLiteral(line, i), TokenKind.OpenParen)
                    ? null
                    : new FirstName(keyword, literal, isAfterColon, isInPattern);
            }

            if (Parser.IsDeclarationKeyword(kind))
            {
                if (!isInBrackets)
                    keyword = i;
                else if (!isVariable)
                    return null;
            }
            else if (kind == TokenKind.Colon || (kind == TokenKind.GreaterThan && line[i - 1].Kind == TokenKind.Minus))
            {
                // After the ':' of a type come its base types.
                if (!isVariable && line[keyword].Kind != TokenKind.FuncKeyword)
                    return null;
                isAfterColon = true;
            }
            else if (kind is TokenKind.Equals or TokenKind.CloseBrace
                || (Parser.IsHardKeyword(kind) && !Parser.IsModifier(kind) && IsAt(line, i + 1, TokenKind.OpenParen)))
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
    /// Finds the names after a row of names that ends with the one at <paramref name="last"/>, when nothing but
    /// invalid characters, literals and marks of a type (<see cref="IsTypeMark"/>) is between them on their line,
    /// as in <c>let static $X</c>, <c>func extern "C" F()</c> or <c>let Int* X</c>. The names of the row may then
    /// be a type, or words that Silk does not have. Any other operator more likely belongs to a value whose
    /// <c>=</c> is missing. So does a literal, unless a name, a <c>:</c>, a <c>=</c> or a <c>(</c> follows it.
    /// </summary>
    /// <returns>The indexes of the names, or <see langword="null"/> when there are none.</returns>
    private static List<int>? RowAfterStrayTokens(ReadOnlySpan<Token> tokens, int last)
    {
        var line = tokens[..EndOfLine(tokens, last)];
        if (PastType(line, last) is not { } start)
            return null;

        for (var i = start; i < line.Length; i++)
        {
            var kind = line[i].Kind;
            if (IsNameAt(line, i))
                return i > start ? Row(line, i) : null;

            if (NameInLiteral(line, i) is { } literal)
            {
                var next = PastLiteral(line, i);
                if (IsNameAt(line, next) || IsAt(line, next, TokenKind.Colon) || IsAt(line, next, TokenKind.OpenParen) || IsAtValue(line, next))
                    return Row(line, literal);
                i = next - 1;
            }
            else if (kind == TokenKind.StringStart)
            {
                if (PastBrackets(line, i) is not { } end)
                    return null;
                i = end - 1;
            }
            else if (!(kind is TokenKind.Invalid or (>= TokenKind.IntegerLiteral and <= TokenKind.CharacterLiteral) || IsTypeMark(line, i)))
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets whether the token at <paramref name="index"/> is a <c>*</c> or <c>&amp;</c> that marks a type, as in
    /// C++: it is written against the name on one side of it only, as in <c>Int* X</c> or <c>Int *X</c>. In
    /// <c>Price * Count</c> it is an operator.
    /// </summary>
    private static bool IsTypeMark(ReadOnlySpan<Token> tokens, int index)
        => tokens[index].Kind is TokenKind.Star or TokenKind.Ampersand
            && IsNameAt(tokens, index + 1)
            && tokens[index - 1].IsJoinedTo(tokens[index]) != tokens[index].IsJoinedTo(tokens[index + 1]);

    /// <summary>
    /// Adds to <paramref name="names"/> the names after each <c>,</c> in a list of variables, as <c>Y</c> in
    /// <c>let X, Y: Int</c>, <c>let X = 1, Y = 2</c> or <c>let (X, Y) = 5</c>. Only invalid characters, modifiers and
    /// a <c>let</c> or <c>var</c> are passed over before them.
    /// </summary>
    /// <param name="line">The tokens up to the end of the list's line.</param>
    /// <param name="start">The index of the token after the first name.</param>
    /// <param name="isInPattern">Whether the first name is in brackets, as in <c>let (X, Y) = 5</c>.</param>
    /// <param name="names">The names, which already have those of the first variable.</param>
    /// <returns>
    /// Whether each variable, the first one included, has a <c>=</c> of its own, and whether a later one has a
    /// <c>var</c>.
    /// </returns>
    private static (bool HaveValues, bool HasVar) AddListedNames(
        ReadOnlySpan<Token> line, int start, bool isInPattern, ImmutableArray<RowName>.Builder names)
    {
        var part = ListPart.Rest;
        var (haveValues, hasVar) = (true, false);

        // Up to this index, a '<' that closed nowhere was looked past. Others before it are not, so that the time
        // stays linear.
        var searched = start;
        for (var i = start; i < line.Length; i++)
        {
            var kind = line[i].Kind;
            if (kind == TokenKind.Comma)
            {
                haveValues &= part == ListPart.Value;
                part = ListPart.NameDue;
            }
            else if (IsAtValue(line, i))
            {
                part = ListPart.Value;
            }
            else if (part == ListPart.NameDue && (IsNameAt(line, i) || NameInLiteral(line, i) is not null))
            {
                if (AddListedRow(line, i, isInPattern, names) is not { } end)
                    break;
                (part, i) = (ListPart.Rest, end - 1);
            }
            else if (part == ListPart.NameDue && (kind is TokenKind.Invalid or TokenKind.LetKeyword or TokenKind.VarKeyword
                || Parser.IsModifier(kind)
                || (isInPattern && kind is TokenKind.OpenParen or TokenKind.OpenBracket)))
            {
                hasVar |= kind == TokenKind.VarKeyword;
            }
            else
            {
                if (part == ListPart.NameDue)
                    part = ListPart.Rest; // No name comes first, so it is not looked for later.

                if (kind == TokenKind.LessThan)
                {
                    if (i < searched)
                        continue;
                    if (PastTypeArguments(line, i, out searched) is { } end)
                        i = end - 1;
                    else if (part != ListPart.Value) // In a value it may be a comparison.
                        break;
                }
                else if (IsOpener(kind))
                {
                    if (PastBrackets(line, i) is not { } end)
                        break;
                    i = end - 1;
                }
            }
        }

        return (haveValues && part == ListPart.Value, hasVar);
    }

    /// <summary>
    /// Adds to <paramref name="names"/> the row of names of one variable in a list, as <c>Int Y</c> in
    /// <c>let Int X, Int Y</c>. It adds none when what follows them follows no declared name, as in
    /// <c>let X = 1, Price + Count</c> or <c>let X, System.Int32</c>.
    /// </summary>
    /// <returns>The index after the row, or <see langword="null"/> when type arguments in it do not end.</returns>
    private static int? AddListedRow(ReadOnlySpan<Token> line, int start, bool isInPattern, ImmutableArray<RowName>.Builder names)
    {
        var count = names.Count;
        var name = NameInLiteral(line, start) ?? start;
        int? end = name != start || !Parser.IsIdentifier(line[start].Kind) ? PastLiteral(line, start) : PastType(line, start);
        while (end is { } next && IsNameAt(line, next))
        {
            names.Add(new RowName(NameToken(line[name]), IsOnlyType: next > name + 1 && Parser.IsIdentifier(line[name].Kind), StartsRow: names.Count == count));
            (name, end) = (next, PastType(line, next));
        }

        if (end is not { } last)
        {
            names.Count = count;
            return null;
        }

        var isQualified = Parser.IsIdentifier(line[name].Kind) && IsAt(line, name + 1, TokenKind.Dot);
        if (!isQualified && (last == line.Length || IsAtValue(line, last) || StartsDelegation(line, last)
            || line[last].Kind is TokenKind.Comma or TokenKind.Colon or TokenKind.OpenBrace or TokenKind.GetKeyword or TokenKind.SetKeyword
            || (isInPattern && line[last].Kind is TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace)))
            names.Add(new RowName(NameToken(line[name]), StartsRow: names.Count == count));
        else
            names.Count = count;
        return last;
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
    /// Gets the index after the literal at <paramref name="index"/>, which has a name (<see cref="NameInLiteral"/>).
    /// </summary>
    private static int PastLiteral(ReadOnlySpan<Token> tokens, int index)
        => tokens[index].Kind == TokenKind.StringStart ? index + 3 : index + 1;

    /// <summary>
    /// Gets <paramref name="token"/> as the token of a name, whose value is a string.
    /// </summary>
    private static Token NameToken(Token token)
        => token.Value is char character
            ? new Token(TokenKind.Identifier, token.Span, character.ToString(), token.LeadingTrivia, token.TrailingTrivia)
            : token;

    private static bool IsNameAt(ReadOnlySpan<Token> tokens, int index)
        => index < tokens.Length && Parser.IsIdentifier(tokens[index].Kind) && !StartsDelegation(tokens, index);

    private static bool IsAt(ReadOnlySpan<Token> tokens, int index, TokenKind kind) => index < tokens.Length && tokens[index].Kind == kind;

    /// <summary>
    /// Gets whether the token at <paramref name="index"/> is a <c>=</c> that starts a value. The two of a <c>==</c>
    /// are none.
    /// </summary>
    private static bool IsAtValue(ReadOnlySpan<Token> tokens, int index)
        => IsAt(tokens, index, TokenKind.Equals)
            && !(IsAt(tokens, index + 1, TokenKind.Equals) && tokens[index].IsJoinedTo(tokens[index + 1]))
            && !(tokens[index - 1].Kind == TokenKind.Equals && tokens[index - 1].IsJoinedTo(tokens[index]));

    private static bool IsOpener(TokenKind kind) => kind == TokenKind.LessThan || Parser.CloserOf(kind) is not null;

    /// <summary>
    /// Gets the index after the token that closes the bracket, <c>&lt;</c> or string that starts at
    /// <paramref name="start"/>, or <see langword="null"/> when it does not close. A closer of another kind is a
    /// stray, and so is the <c>></c> of a <c>-></c>. Inside other brackets, a <c>&lt;</c> opens nothing.
    /// </summary>
    internal static int? PastBrackets(ReadOnlySpan<Token> tokens, int start)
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
    /// name. A bracket does not show it after a modifier, or after a second keyword in a <c>let</c> or <c>var</c>,
    /// because the name may come later, as in <c>let private (P, Q) = 5</c> or <c>let func (a: A) F()</c>.
    /// </summary>
    private static bool IsKeywordAsName(ReadOnlySpan<Token> tokens, int index)
    {
        if (index >= tokens.Length || !Parser.IsHardKeyword(tokens[index].Kind))
            return false;
        if (index + 1 == tokens.Length || tokens[index].IsLastOnLineBefore(tokens[index + 1]) || StartsDelegation(tokens, index + 1))
            return true;

        return tokens[index + 1].Kind switch
        {
            TokenKind.Colon or TokenKind.Equals or TokenKind.Comma or TokenKind.Semicolon => true,
            TokenKind.OpenParen or TokenKind.LessThan or TokenKind.OpenBrace => !Parser.IsModifier(tokens[index].Kind)
                && !(Parser.IsDeclarationKeyword(tokens[index].Kind) && tokens[index - 1].Kind is TokenKind.LetKeyword or TokenKind.VarKeyword),
            _ => false,
        };
    }
}
