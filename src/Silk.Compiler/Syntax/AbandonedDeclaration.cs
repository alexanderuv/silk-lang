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
/// words that Silk does not have (<c>NamesUnless</c>). A list of variables, as in <c>let X, Y: Int</c> or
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
    /// Gets the last name of a <c>func</c>, <c>let</c> or <c>var</c> with a dot before it, as the <c>F</c> in
    /// <c>func A.F(</c>, or in <c>override A.F(</c> without the keyword, and those of the variables listed after it, as in
    /// <c>let A.P, A.Q: Int</c>. In the body of a type, the declaration then implements these members of the interface
    /// <c>A</c> explicitly. When a variable has several names in a row, as in <c>let Int A.P</c>, it may be meant to.
    /// </summary>
    public ImmutableArray<Token> NamesAfterDot { get; private init; } = [];

    /// <summary>
    /// Gets whether the declaration has none of the <see cref="Names"/> in the body of a type, only the
    /// <see cref="NamesAfterDot"/>.
    /// </summary>
    public bool IsExplicit { get; private init; }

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
    /// Whether a <c>:</c> or <c>-></c> comes before it and no <c>:</c> after it, as in <c>let : Int = 5</c>. It is
    /// then the declared name only if it names no type.
    /// </param>
    /// <param name="IsDeclared">
    /// Whether it may be the declared name also when it names a type, as in <c>val Version = 1</c>: it is the last name of
    /// a declaration without a keyword of Silk, so the word before it need not be its type.
    /// </param>
    public readonly record struct RowName(
        Token Token, bool IsOnlyType = false, bool StartsRow = false, bool IsAfterColon = false, bool IsDeclared = false);

    /// <summary>
    /// Returns the same declaration with the <see cref="NamesAfterDot"/> of the names at the indexes in <paramref name="row"/>
    /// (<c>Row</c>).
    /// </summary>
    private AbandonedDeclaration WithNamesAfterDots(ReadOnlySpan<Token> tokens, List<int> row)
    {
        // A name too many, as that of a type or one in the brackets of a value, only leaves out an error.
        var names = ImmutableArray.CreateBuilder<Token>();
        var last = row[^1];
        foreach (var name in row)
        {
            last = LastOfDottedName(tokens, name);
            if (last != name)
                names.Add(NameToken(tokens[last]));
        }

        if (last == row[^1])
            return this with { NamesAfterDot = names.DrainToImmutable() };

        var line = tokens[..EndOfLine(tokens, last)];
        for (var i = last + 1; i + 1 < line.Length; i++)
        {
            if (line[i].Kind == TokenKind.Comma && Parser.IsIdentifier(line[i + 1].Kind) && LastOfDottedName(line, i + 1) is var listed && listed != i + 1)
                names.Add(NameToken(line[listed]));
        }

        return this with { NamesAfterDot = names.DrainToImmutable(), IsExplicit = row.Count == 1 };
    }

    /// <summary>
    /// Gets the names at the indexes in <paramref name="row"/> (<c>Row</c>), and which of them can only be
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
                    if (PastTypeArguments(tokens, i, out _) is not { } end)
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
    /// type's <c>-&gt;</c> closes nothing. <paramref name="stop"/> is the index of what comes first, or that after
    /// the <c>&gt;</c>.
    /// </summary>
    private static int? PastTypeArguments(ReadOnlySpan<Token> tokens, int start, out int stop)
    {
        var depth = 0;
        for (stop = start; stop < tokens.Length; stop++)
        {
            switch (tokens[stop].Kind)
            {
                case TokenKind.LessThan:
                    depth++;
                    break;
                case TokenKind.GreaterThan when tokens[stop - 1].Kind != TokenKind.Minus:
                    if (--depth == 0)
                        return ++stop;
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
    /// accessor too, unless it is where the type is due, as in <c>let X get = 1</c>. After a <c>by</c> that starts a
    /// line, the <c>=</c> assigns to a variable of that name.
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
                case TokenKind.ByKeyword when depth == 0 && tokens[i - 1].IsLastOnLineBefore(tokens[i]):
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
    /// Gets the first of <see cref="Names"/>, which is the only one in a declaration of a type, or
    /// <see langword="null"/> when there is none.
    /// </summary>
    public Token? Name => Names is [var name, ..] ? name.Token : null;
}
