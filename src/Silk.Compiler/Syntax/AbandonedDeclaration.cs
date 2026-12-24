using System.Collections.Immutable;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The declaration or type member an abandoned construct started, read from its tokens: the declaration
/// keyword after any modifiers, misplaced parameter modifiers included, and the names it
/// may declare if the parser got that far.
/// </summary>
/// <param name="Keyword">
/// The keyword, such as <c>func</c>, <c>let</c> or <c>init</c>. A declaration that has only modifiers, as in
/// <c>public Count: Int = 5</c> or <c>public Int Count = 5</c>, counts as a <c>func</c> when a <c>(</c> or
/// <c>&lt;</c> follows its name, and as a <c>var</c> otherwise. Of several keywords it is the last, but
/// <c>func let F()</c> counts as a <c>func</c>.
/// </param>
/// <param name="Names">
/// The name where the declared one is due, or none when there is none. A variable or function has several when
/// names follow each other on its line, as in <c>let Int Count</c> or <c>public static Int Count</c>. The
/// declared one is probably the last, but it is the first in <c>let Count Int</c>, and the others are types or
/// words that Silk does not have (<see cref="NamesUnless"/>). A list of variables, as in <c>let X, Y: Int</c> or
/// <c>let (P, Q) = 5</c>, has a row for each. Tokens before the name that cannot start one, as in <c>let $Size</c>
/// or <c>func (a: A) F()</c>, are passed over. An extension function, as in <c>func String.F()</c>, has none,
/// because its name alone means nothing.
/// </param>
/// <param name="IsAssignable">
/// Whether an assignment to its name may be right: it is anything but a <c>let</c> with a value
/// (<see cref="HasValue"/>). A <c>func</c> may have been meant as a <c>var</c>, and with both <c>let</c> and
/// <c>var</c>, which one is right is not known. A list is assignable when one of its variables has no value.
/// </param>
internal readonly partial record struct AbandonedDeclaration(
    TokenKind Keyword, ImmutableArray<AbandonedDeclaration.RowName> Names, bool IsAssignable)
{
    /// <summary>
    /// A name in the row of names where the declared one is due.
    /// </summary>
    /// <param name="Token">The name.</param>
    /// <param name="IsOnlyType">
    /// Whether it can only be a type, because a <c>?</c>, <c>[]</c>, type arguments or a dot follows it and
    /// then another name, as in <c>let Int? Count</c>.
    /// </param>
    /// <param name="StartsRow">Whether it is the first name of its row.</param>
    /// <param name="IsAfterColon">
    /// Whether a <c>:</c> comes before it and none after it, as in <c>let : Int = 5</c>. It is then the declared
    /// name only if it names no type.
    /// </param>
    public readonly record struct RowName(Token Token, bool IsOnlyType = false, bool StartsRow = false, bool IsAfterColon = false);

    /// <summary>
    /// Reads the declaration that <paramref name="tokens"/> start, or returns
    /// <see langword="null"/> when they start none.
    /// </summary>
    public static AbandonedDeclaration? From(ImmutableArray<Token> tokens)
    {
        var i = PastModifiers(tokens.AsSpan(), 0);
        if (i == tokens.Length)
            return null;
        if (tokens[i].Kind is TokenKind.InitKeyword or TokenKind.SubscriptKeyword)
            return new AbandonedDeclaration(tokens[i].Kind, [], IsAssignable: true);
        if (!Parser.IsDeclarationKeyword(tokens[i].Kind))
        {
            if (RowWithoutKeyword(tokens.AsSpan(), 0) is not { } rowWithoutKeyword)
                return null;

            return new AbandonedDeclaration(
                IsFunctionName(tokens.AsSpan(), rowWithoutKeyword[^1]) ? TokenKind.FuncKeyword : TokenKind.VarKeyword,
                NamesOf(tokens.AsSpan(), rowWithoutKeyword, mayHaveTypeParameters: false),
                IsAssignable: true);
        }

        // Its name may come after other keywords, as in 'let var X'. Without one, a keyword where the
        // name is due, as in 'let class: Int', is the name: a member can be used by it. Otherwise the name comes
        // after tokens that cannot start one, if it has one.
        var keyword = i;
        var start = i + 1;
        while (start < tokens.Length && !Parser.IsIdentifier(tokens[start].Kind)
            && (Parser.IsModifier(tokens[start].Kind) || Parser.IsDeclarationKeyword(tokens[start].Kind)))
        {
            if (Parser.IsDeclarationKeyword(tokens[start].Kind))
                keyword = start;
            start++;
        }

        var (isAfterColon, isInPattern) = (false, false);
        if (start == tokens.Length || !Parser.IsIdentifier(tokens[start].Kind))
        {
            if (!IsKeywordAsName(tokens.AsSpan(), i + 1) && FindNameAfterStrayTokens(tokens.AsSpan(), keyword, start) is { } found)
                (keyword, start, isAfterColon, isInPattern) = found;
            else if (i + 1 < tokens.Length && Parser.IsHardKeyword(tokens[i + 1].Kind))
                (keyword, start) = (i, i + 1);
            else
                return new AbandonedDeclaration(tokens[i].Kind, [], IsAssignable: true);
        }

        var row = Row(tokens.AsSpan(), start);
        if (tokens[keyword].Kind is TokenKind.LetKeyword or TokenKind.VarKeyword or TokenKind.FuncKeyword
            && RowAfterStrayToken(tokens.AsSpan(), keyword, row[^1]) is { } later)
            row.AddRange(later);

        var end = row[^1] + 1;
        if (isAfterColon && tokens[keyword].Kind == TokenKind.FuncKeyword
            && !(end < tokens.Length && tokens[end].Kind == TokenKind.OpenParen))
            return new AbandonedDeclaration(TokenKind.FuncKeyword, [], IsAssignable: true); // It is the return type.

        if (tokens[keyword].Kind is TokenKind.LetKeyword or TokenKind.VarKeyword
            && tokens[i..keyword].Any(static token => token.Kind == TokenKind.FuncKeyword)
            && IsFunctionName(tokens.AsSpan(), row[^1]))
        {
            while (tokens[keyword].Kind != TokenKind.FuncKeyword)
                keyword--;
        }

        var mayHaveTypeParameters = false;
        switch (tokens[keyword].Kind)
        {
            case TokenKind.LetKeyword or TokenKind.VarKeyword:
                if (row.FindIndex(1, index => StartsDelegation(tokens.AsSpan(), index)) is var by and > 0)
                {
                    end = row[by];
                    row.RemoveRange(by, row.Count - by);
                }

                break;

            case TokenKind.FuncKeyword:
                // An extension function declares no name: the one before the dot is the type it extends, also
                // after a type, as in 'func Int String.F()'. But in 'func F System.Int32 { }', where no
                // parameters follow, that is the return type of F.
                var last = row[^1];
                mayHaveTypeParameters = !IsFunctionName(tokens.AsSpan(), last);
                if (LastOfDottedName(tokens.AsSpan(), last) is var member && member != last)
                {
                    row.RemoveAt(row.Count - 1);
                    if (HasParameters(tokens.AsSpan(), member))
                        row.Clear();
                }

                break;

            // The identifier after it is the type it extends.
            case TokenKind.ExtensionKeyword:
                row.Clear();
                break;

            default:
                row.RemoveRange(1, row.Count - 1);
                break;
        }

        var names = NamesOf(tokens.AsSpan(), row, mayHaveTypeParameters);
        if (tokens[keyword].Kind is not (TokenKind.LetKeyword or TokenKind.VarKeyword))
            return new AbandonedDeclaration(tokens[keyword].Kind, names, IsAssignable: true);

        if (isAfterColon && names is [var only] && !(end < tokens.Length && tokens[end].Kind == TokenKind.Colon))
            names = [only with { IsAfterColon = true }];

        var allNames = names.ToBuilder();
        var haveValues = AddListedNames(tokens.AsSpan()[..EndOfLine(tokens.AsSpan(), end - 1)], end, allNames);
        if (allNames.Count == names.Length || isInPattern)
            haveValues = HasValue(tokens, row[names.TakeWhile(static name => name.IsOnlyType).Count()]);
        var isAssignable = tokens[i..start].Any(static token => token.Kind == TokenKind.VarKeyword) || !haveValues;
        return new AbandonedDeclaration(tokens[keyword].Kind, allNames.ToImmutable(), isAssignable);
    }

    /// <summary>
    /// Gets whether a declaration without a keyword starts at <paramref name="start"/>
    /// (<see cref="RowWithoutKeyword"/>).
    /// </summary>
    public static bool StartsWithoutKeyword(ReadOnlySpan<Token> tokens, int start) => RowWithoutKeyword(tokens, start) is not null;

    /// <summary>
    /// Gets the names of the declaration without a keyword that starts at <paramref name="start"/>. It has either
    /// of these forms:
    /// <list type="bullet">
    /// <item>A modifier and one name, with a <c>:</c>, <c>(</c>, <c>&lt;</c>, <c>=</c> or <c>{</c> after it on its
    /// line, as in <c>public Count: Int</c>. The modifier may be an <c>infix</c>, although
    /// <c>infix And (b)</c> may be a call in an expression too.</item>
    /// <item>Two or more names in a row (<see cref="Row"/>), the last of which is declared, as in
    /// <c>public Int Count</c> or <c>public static Int Count</c>. It has a modifier before one of them, but not
    /// always before the first, as in <c>static public Int Count</c>. After an <c>infix</c>, which may be a name in
    /// an expression, as in <c>infix And b</c>, the last name must be that of a function.</item>
    /// </list>
    /// </summary>
    /// <returns>The indexes of the names, or <see langword="null"/> when there is no such declaration.</returns>
    private static List<int>? RowWithoutKeyword(ReadOnlySpan<Token> tokens, int start)
    {
        var first = PastModifiers(tokens, start);

        // The last modifier may be the name, as in 'private infix: Int'.
        if (first > start && Parser.IsIdentifier(tokens[first - 1].Kind)
            && !(first < tokens.Length && Parser.IsIdentifier(tokens[first].Kind)))
            first--;
        if (first >= tokens.Length || !Parser.IsIdentifier(tokens[first].Kind))
            return null;

        var row = Row(tokens, first);
        var hasModifier = false;
        foreach (var token in tokens[start..first])
            hasModifier |= Parser.IsModifier(token.Kind);
        foreach (var token in tokens[first..row[^1]])
            hasModifier |= Parser.IsModifier(token.Kind) && !Parser.IsIdentifier(token.Kind);

        var isDeclaration = row.Count == 1
            ? HasDeclarationAfterName(tokens, first)
            : first == start || tokens[first - 1].Kind != TokenKind.InfixKeyword || IsFunctionName(tokens, row[^1]);
        return hasModifier && isDeclaration ? row : null;
    }

    /// <summary>
    /// Gets whether the token after the name at <paramref name="index"/>, on its line, shows that the name is that
    /// of a declaration.
    /// </summary>
    private static bool HasDeclarationAfterName(ReadOnlySpan<Token> tokens, int index)
        => index + 1 < tokens.Length
            && !tokens[index].IsLastOnLineBefore(tokens[index + 1])
            && tokens[index + 1].Kind is TokenKind.Colon or TokenKind.OpenParen or TokenKind.LessThan or TokenKind.Equals or TokenKind.OpenBrace;

    /// <summary>
    /// Gets the indexes of the names in a row that start with the one at <paramref name="start"/>: those that
    /// follow each other on its line, with nothing but modifiers and the rest of a type, such as <c>?</c> or
    /// type arguments, between them. A <c>by</c> after the first one is the last, because a name after it is
    /// more likely what a property delegates to, as in <c>public Int X by lazy</c>. A name in a literal may be the
    /// first one, as in <c>let "Size" Int</c>.
    /// </summary>
    private static List<int> Row(ReadOnlySpan<Token> tokens, int start)
    {
        if (!Parser.IsIdentifier(tokens[start].Kind))
        {
            var next = tokens[start].Kind is TokenKind.StringContent or TokenKind.InterpolatedIdentifier ? start + 2 : start + 1;
            return !Parser.IsHardKeyword(tokens[start].Kind) && IsNameAt(tokens, next) && !tokens[next - 1].IsLastOnLineBefore(tokens[next])
                ? [start, .. Row(tokens, next)]
                : [start];
        }

        List<int> row = [start];

        // Nothing past this end is looked at, so that the time stays linear when many rows are read.
        var end = start + 1;
        while (end < tokens.Length && !tokens[end - 1].IsLastOnLineBefore(tokens[end])
            && tokens[end].Kind is not (TokenKind.Semicolon or TokenKind.CloseBrace)
            && (!Parser.IsDeclarationKeyword(tokens[end].Kind) || Parser.IsIdentifier(tokens[end].Kind)))
            end++;

        var line = tokens[..end];
        while ((tokens[row[^1]].Kind != TokenKind.ByKeyword || row.Count == 1)
            && PastType(line, row[^1]) is { } next
            && PastModifiers(line, next, includesInfix: false) is var name
            && name < end && Parser.IsIdentifier(line[name].Kind))
            row.Add(name);

        return row;
    }

    /// <summary>
    /// Gets the names at the indexes in <paramref name="row"/> (<see cref="Row"/>), and which of them can only be
    /// types. The last one may always be the declared name. With <paramref name="mayHaveTypeParameters"/>, a
    /// <c>&lt;</c> after a name shows nothing: the <c>&lt;T&gt;</c> in <c>func F&lt;T&gt; Int = 1</c> may be the
    /// type parameters of <c>F</c>, whose <c>()</c> is missing.
    /// </summary>
    private static ImmutableArray<RowName> NamesOf(ReadOnlySpan<Token> tokens, List<int> row, bool mayHaveTypeParameters)
    {
        var names = ImmutableArray.CreateBuilder<RowName>(row.Count);
        for (var i = 0; i < row.Count; i++)
        {
            var isOnlyType = i + 1 < row.Count && tokens[row[i] + 1].Kind switch
            {
                TokenKind.Question or TokenKind.QuestionQuestion or TokenKind.OpenBracket or TokenKind.QuestionOpenBracket or TokenKind.Dot => true,
                TokenKind.LessThan => !mayHaveTypeParameters,
                _ => false,
            };
            names.Add(new RowName(NameToken(tokens[row[i]]), isOnlyType, StartsRow: i == 0));
        }

        return names.MoveToImmutable();
    }

    /// <summary>
    /// Gets the index of the first token from <paramref name="start"/> on that is no modifier, also none of a
    /// parameter. Without <paramref name="includesInfix"/>, a modifier that can be a name is none.
    /// </summary>
    private static int PastModifiers(ReadOnlySpan<Token> tokens, int start, bool includesInfix = true)
    {
        var i = start;
        while (i < tokens.Length
            && (includesInfix || !Parser.IsIdentifier(tokens[i].Kind))
            && (Parser.IsModifier(tokens[i].Kind) || tokens[i].Kind is TokenKind.RefKeyword or TokenKind.VarargKeyword))
            i++;
        return i;
    }

    /// <summary>
    /// Gets whether the <c>by</c> at <paramref name="index"/>, in a <c>let</c> or <c>var</c>, starts a delegation
    /// and is no name. A name has a <c>=</c> or <c>:</c> after it.
    /// </summary>
    private static bool StartsDelegation(ReadOnlySpan<Token> tokens, int index)
        => tokens[index].Kind == TokenKind.ByKeyword
            && !(index + 1 < tokens.Length && tokens[index + 1].Kind is TokenKind.Equals or TokenKind.Colon);

    /// <summary>
    /// Gets whether the name at <paramref name="index"/> has parameters or type parameters after it.
    /// </summary>
    private static bool IsFunctionName(ReadOnlySpan<Token> tokens, int index)
        => index + 1 < tokens.Length && tokens[index + 1].Kind is TokenKind.OpenParen or TokenKind.LessThan;

    /// <summary>
    /// Gets the index of the last of the names separated by dots that start at <paramref name="start"/>, each
    /// of which may be a type with type arguments, a <c>?</c> or <c>[]</c>: that of <c>F</c> in
    /// <c>List&lt;Int&gt;?.F()</c>, or <paramref name="start"/> itself when no dot and name follow.
    /// </summary>
    private static int LastOfDottedName(ReadOnlySpan<Token> tokens, int start)
    {
        var last = start;
        while (PastType(tokens, last, includesNested: false) is { } end
            && end + 1 < tokens.Length
            && tokens[end].Kind is TokenKind.Dot or TokenKind.QuestionDot
            && Parser.IsIdentifier(tokens[end + 1].Kind))
        {
            last = end + 1;
        }

        return last;
    }

    /// <summary>
    /// Gets whether the name at <paramref name="index"/> has parameters after it, or type parameters that are
    /// no type arguments, as in <c>F&lt;T : Any&gt;</c>.
    /// </summary>
    private static bool HasParameters(ReadOnlySpan<Token> tokens, int index)
        => PastType(tokens, index) is not { } end || end < tokens.Length && tokens[end].Kind == TokenKind.OpenParen;

    /// <summary>
    /// Gets the index after the type whose name is at <paramref name="start"/>, with the <c>?</c>,
    /// <c>[]</c>, type arguments and nested names after it, or <see langword="null"/> when its type
    /// arguments do not end. Without <paramref name="includesNested"/>, it stops at a dot.
    /// </summary>
    private static int? PastType(ReadOnlySpan<Token> tokens, int start, bool includesNested = true)
    {
        var i = start + 1;
        while (i < tokens.Length)
        {
            var next = i + 1 < tokens.Length ? tokens[i + 1].Kind : TokenKind.EndOfFile;
            switch (tokens[i].Kind)
            {
                case TokenKind.Question or TokenKind.QuestionQuestion: // 'Int??' is no type, but is meant as one.
                    i++;
                    break;
                case TokenKind.OpenBracket or TokenKind.QuestionOpenBracket when next == TokenKind.CloseBracket:
                case TokenKind.Dot when includesNested && Parser.IsIdentifier(next):
                    i += 2;
                    break;
                case TokenKind.LessThan:
                    if (PastTypeArguments(tokens, i) is not { } end)
                        return null;
                    i = end;
                    break;
                default:
                    return i;
            }
        }

        return i;
    }

    /// <summary>
    /// Gets the index after the <c>&gt;</c> that closes the <c>&lt;</c> at <paramref name="start"/>, or
    /// <see langword="null"/> when something that is in no type comes first. The <c>&gt;</c> of a function
    /// type's <c>-&gt;</c> closes nothing.
    /// </summary>
    private static int? PastTypeArguments(ReadOnlySpan<Token> tokens, int start)
    {
        var depth = 0;
        for (var i = start; i < tokens.Length; i++)
        {
            switch (tokens[i].Kind)
            {
                case TokenKind.LessThan:
                    depth++;
                    break;
                case TokenKind.GreaterThan when tokens[i - 1].Kind != TokenKind.Minus:
                    if (--depth == 0)
                        return i + 1;
                    break;
                case var kind when !MayBeInTypeArguments(kind):
                    return null;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets whether a token of <paramref name="kind"/> may be in type arguments, or start or end them.
    /// </summary>
    public static bool MayBeInTypeArguments(TokenKind kind)
        => kind is TokenKind.LessThan or TokenKind.GreaterThan or TokenKind.Minus or TokenKind.Comma or TokenKind.Dot
                or TokenKind.Question or TokenKind.QuestionQuestion or TokenKind.QuestionDot or TokenKind.QuestionOpenBracket
                or TokenKind.OpenBracket or TokenKind.CloseBracket or TokenKind.OpenParen or TokenKind.CloseParen
            || Parser.IsIdentifier(kind);

    /// <summary>
    /// Gets whether <paramref name="tokens"/>, those of a <c>let</c> whose name is at <paramref name="name"/>,
    /// give it a value: a <c>=</c> outside any brackets and before the accessors. A later one, or one inside
    /// brackets, belongs to an accessor or a parameter. A <c>get</c> or <c>set</c> without a <c>(</c> is an
    /// accessor too, unless it is where the type is due, as in <c>let X get = 1</c>.
    /// </summary>
    private static bool HasValue(ImmutableArray<Token> tokens, int name)
    {
        var depth = 0;
        for (var i = name + 1; i < tokens.Length; i++)
        {
            switch (tokens[i].Kind)
            {
                case TokenKind.GetKeyword or TokenKind.SetKeyword
                    when depth == 0
                        && (i > name + 1 && tokens[i - 1].Kind != TokenKind.Colon
                            || i + 1 < tokens.Length && tokens[i + 1].Kind == TokenKind.OpenParen):
                    return false;
                case TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.OpenBrace:
                    depth++;
                    break;
                // One that closes nothing may be what broke the declaration.
                case TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace when depth > 0:
                    depth--;
                    break;
                case TokenKind.Equals when depth == 0:
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets whether the declaration declares a type.
    /// </summary>
    public bool IsType => Keyword is TokenKind.ClassKeyword or TokenKind.StructKeyword or TokenKind.InterfaceKeyword
        or TokenKind.ObjectKeyword or TokenKind.EnumKeyword;

    /// <summary>
    /// Gets the first of <see cref="Names"/>, which is the only one in a declaration of a type, or
    /// <see langword="null"/> when there is none.
    /// </summary>
    public Token? Name => Names is [var name, ..] ? name.Token : null;

    /// <summary>
    /// Gets the names that the declaration may declare, each once: all <see cref="Names"/> but those that are
    /// types, as <paramref name="isType"/> says. Of two types next to each other in a row, as in
    /// <c>public static Config Config</c>, either may be the declared name, and so is a type that is the only name of
    /// its row, unless it comes after a <c>:</c> (<see cref="RowName.IsAfterColon"/>).
    /// </summary>
    public IEnumerable<string> NamesUnless(Func<string, bool> isType)
    {
        bool[] areTypes = [.. Names.Select(name => name.IsOnlyType || name.Token.Value is string text && isType(text))];
        List<string> names = [];
        for (var i = 0; i < areTypes.Length; i++)
        {
            var (isFirst, isLast) = (Names[i].StartsRow, i + 1 == areTypes.Length || Names[i + 1].StartsRow);
            var isNextToType = !isFirst && areTypes[i - 1] || !isLast && areTypes[i + 1];
            var isOnlyName = isFirst && isLast && !Names[i].IsAfterColon;
            if (!Names[i].IsOnlyType && Names[i].Token.Value is string name && (!areTypes[i] || isNextToType || isOnlyName))
                names.Add(name);
        }

        return names.Distinct();
    }

    /// <summary>
    /// Gets whether the declaration may declare <paramref name="name"/>.
    /// </summary>
    public bool MayDeclare(string name) => Names.Any(candidate => !candidate.IsOnlyType && name.Equals(candidate.Token.Value));
}
