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
/// (<see cref="ReadAfterName"/>). A <c>func</c> may have been meant as a <c>var</c>, and with both <c>let</c> and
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
    /// Gets where the first accessor of a <c>let</c> or <c>var</c> starts, or <see langword="null"/> if it has none or the declaration
    /// has neither keyword, as <c>public static Int Count</c>. The error is then before any accessor.
    /// </summary>
    public int? AccessorsStart { get; private init; }

    /// <summary>
    /// Gets whether the declaration may be a parameter of one before it: no <c>{</c> of a body comes before it, but a <c>(</c> that nothing
    /// closes, or the start of text that may be among parameters itself, as the <c>class Int, m: Int)</c> of <c>func F(n: class Int, m: Int)</c>.
    /// </summary>
    public bool MayBeParameter { get; private init; }

    /// <summary>
    /// Gets whether the declaration is a <c>let</c> or <c>var</c>, and no parameter.
    /// </summary>
    public bool IsProperty => Keyword is TokenKind.LetKeyword or TokenKind.VarKeyword && !MayBeParameter;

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

            // In 'Int A.F(', the name before the parameters is that of the function, and the others are types. In 'Int A.P =',
            // nothing shows which name is declared.
            var lastName = LastOfDottedName(tokens.AsSpan(), rowWithoutKeyword[^1]);
            if (!IsFunctionName(tokens.AsSpan(), lastName))
            {
                return new AbandonedDeclaration(TokenKind.VarKeyword, NamesWithoutKeyword(tokens.AsSpan(), rowWithoutKeyword), IsAssignable: true)
                    .WithNamesAfterDots(tokens.AsSpan(), rowWithoutKeyword);
            }

            return lastName == rowWithoutKeyword[^1]
                ? new AbandonedDeclaration(TokenKind.FuncKeyword, NamesWithoutKeyword(tokens.AsSpan(), rowWithoutKeyword), IsAssignable: true)
                : new AbandonedDeclaration(TokenKind.FuncKeyword, [], IsAssignable: true).WithNamesAfterDots(tokens.AsSpan(), [rowWithoutKeyword[^1]]);
        }

        if (FindFirstName(tokens.AsSpan(), i) is not { } first)
            return new AbandonedDeclaration(tokens[i].Kind, [], IsAssignable: true);

        var keyword = first.Keyword;
        var row = Row(tokens.AsSpan(), first.Name);
        if (tokens[keyword].Kind is TokenKind.LetKeyword or TokenKind.VarKeyword or TokenKind.FuncKeyword
            && RowAfterStrayTokens(tokens.AsSpan(), row[^1]) is { } later)
            row.AddRange(later);

        if (tokens[keyword].Kind is TokenKind.LetKeyword or TokenKind.VarKeyword
            && tokens[i..keyword].Any(static token => token.Kind == TokenKind.FuncKeyword)
            && IsFunctionName(tokens.AsSpan(), row[^1]))
        {
            while (tokens[keyword].Kind != TokenKind.FuncKeyword)
                keyword--;
        }

        var mayHaveTypeParameters = false;
        int? explicitName = null;
        switch (tokens[keyword].Kind)
        {
            case TokenKind.LetKeyword or TokenKind.VarKeyword:
                return OfVariables(tokens, first with { Keyword = keyword }, row, hasVar: tokens[i..first.Name].Any(static token => token.Kind == TokenKind.VarKeyword))
                    .WithNamesAfterDots(tokens.AsSpan(), row);

            case TokenKind.FuncKeyword:
                // An extension function declares no name: the one before the dot is the type it extends, also
                // after a type, as in 'func Int String.F()'. But in 'func F System.Int32 { }', where no
                // parameters follow, that is the return type of F.
                var last = row[^1];
                mayHaveTypeParameters = !IsFunctionName(tokens.AsSpan(), last);
                if (first.IsAfterColon && !(last + 1 < tokens.Length && tokens[last + 1].Kind == TokenKind.OpenParen))
                {
                    row.Clear(); // It is the return type.
                }
                else if (LastOfDottedName(tokens.AsSpan(), last) is var member && member != last)
                {
                    row.RemoveAt(row.Count - 1);
                    if (HasParameters(tokens.AsSpan(), member))
                    {
                        row.Clear();
                        explicitName = last;
                    }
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

        var declaration = new AbandonedDeclaration(tokens[keyword].Kind, NamesOf(tokens.AsSpan(), row, mayHaveTypeParameters), IsAssignable: true);
        return explicitName is { } name ? declaration.WithNamesAfterDots(tokens.AsSpan(), [name]) : declaration;
    }

    /// <summary>
    /// Returns the same declaration with the <see cref="NamesAfterDot"/> of the names at the indexes in <paramref name="row"/>
    /// (<see cref="Row"/>).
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
    /// Reads the declaration that the <paramref name="tokens"/> of an error node start (<see cref="From"/>), also when
    /// it comes after brackets or dots, as in <c>(var X: Int = 0)</c>, and modifiers before them, as in
    /// <c>private ( var X: Int = 0</c>.
    /// </summary>
    public static AbandonedDeclaration? FromErrorNode(ImmutableArray<Token> tokens)
    {
        if (From(tokens) is { } declaration)
            return declaration;

        var start = 0;
        while (PastModifiers(tokens.AsSpan(), start) is var stray && stray < tokens.Length && IsOpenBracketOrDot(tokens[stray].Kind))
            start = stray + 1;
        return From(tokens[start..]);
    }

    /// <summary>
    /// Reads the declaration that <paramref name="tokens"/> start after annotations and stray tokens (<see cref="PastText"/>), as in
    /// <c>[A] public F(</c>, or returns <see langword="null"/> when there is none.
    /// </summary>
    public static AbandonedDeclaration? FromAfterText(ImmutableArray<Token> tokens) => From(tokens[PastText(tokens.AsSpan())..]);

    /// <summary>
    /// Gets whether a token of <paramref name="kind"/> before the keyword of a declaration abandons the declaration
    /// too: a bracket may hold parameters, and the keyword after a dot may be the name of a member.
    /// </summary>
    public static bool IsOpenBracketOrDot(TokenKind kind)
        => kind is TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.QuestionOpenBracket or TokenKind.Dot or TokenKind.QuestionDot;

    /// <summary>
    /// Gets whether <paramref name="tokens"/> start with a <c>get</c> or <c>set</c>, after nothing but text before a
    /// declaration (<see cref="PastText"/>), modifiers, keywords and names on its line, as in <c>static get()</c>,
    /// <c>[A] set(v)</c> or <c>public func get()</c>. It is a name when a <c>:</c> follows it, and an accessor of
    /// another property after a <c>let</c> or <c>var</c> with one name, as in <c>let Y get()</c>.
    /// </summary>
    public static bool StartsAccessor(ImmutableArray<Token> tokens)
    {
        var span = tokens.AsSpan();
        var isInVariable = false;
        var names = 0;
        for (var i = PastText(span); i < span.Length;)
        {
            // A line that ends in a name may be a whole declaration, as 'private Y' before a 'get' of its own.
            if (names > 0 && span[i - 1].IsLastOnLineBefore(span[i]))
                return false;

            var kind = span[i].Kind;
            if (kind is TokenKind.GetKeyword or TokenKind.SetKeyword)
                return !(i + 1 < span.Length && span[i + 1].Kind == TokenKind.Colon) && !(isInVariable && names == 1);

            if (Parser.IsModifier(kind) || Parser.IsDeclarationKeyword(kind) || kind is TokenKind.InitKeyword or TokenKind.SubscriptKeyword)
            {
                isInVariable |= kind is TokenKind.LetKeyword or TokenKind.VarKeyword;
                i++;
            }
            else if (Parser.IsIdentifier(kind) && PastType(span, i) is { } next)
            {
                names++;
                i = next;
            }
            else
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets whether <paramref name="tokens"/> start with a declaration that has a name, after nothing but text
    /// before it (<see cref="PastText"/>), or with an <c>init</c> or <c>subscript</c> if they are
    /// <paramref name="inType"/>. A name also counts without a modifier when a <c>:</c> follows it, as in
    /// <c>Y: Int</c>, and after a modifier at the end of its line, as in <c>private Y</c>.
    /// </summary>
    public static bool DeclaresName(ImmutableArray<Token> tokens, bool inType)
    {
        tokens = tokens[PastText(tokens.AsSpan())..];
        var span = tokens.AsSpan();
        var name = PastModifiers(span, 0);
        if (From(tokens) is { Keyword: var keyword, Names: var names, IsExplicit: var isExplicit })
        {
            if (keyword is TokenKind.InitKeyword or TokenKind.SubscriptKeyword)
                return inType;

            // An extension and an extension function have a name that they do not declare. The name in
            // 'let : Int = 5' is probably a type.
            return names.Any(static name => !name.IsAfterColon) || isExplicit || (name + 1 < span.Length && Parser.IsIdentifier(span[name + 1].Kind));
        }

        if (name == span.Length || !Parser.IsIdentifier(span[name].Kind))
            return false;

        var last = Row(span, name)[^1];
        return last + 1 == span.Length || span[last].IsLastOnLineBefore(span[last + 1])
            ? name > 0
            : span[last + 1].Kind == TokenKind.Colon;
    }

    /// <summary>
    /// Gets whether <paramref name="tokens"/> are nothing but annotations, as in <c>[A]</c> or <c>@A(1)</c>.
    /// </summary>
    public static bool AreAnnotations(ImmutableArray<Token> tokens)
    {
        var span = tokens.AsSpan();
        var bracketEnds = EndsOfBrackets(span);
        var i = 0;
        while (i < span.Length && PastAnnotation(span, i, bracketEnds) is { } next)
            i = next;
        return i == tokens.Length;
    }

    /// <summary>
    /// Gets the index of the first token that may start a declaration, after annotations and stray tokens. Those
    /// that end a line, unlike annotations, belong to nothing after it, so nothing starts one then, and the index
    /// is the end of <paramref name="tokens"/>. A bracket that is not closed is a stray token, and what it holds
    /// is not skipped: the index in <c>[A let Y: Int</c> is that of <c>A</c>.
    /// </summary>
    private static int PastText(ReadOnlySpan<Token> tokens)
    {
        var bracketEnds = EndsOfBrackets(tokens);
        var i = 0;
        while (i < tokens.Length)
        {
            if (PastAnnotation(tokens, i, bracketEnds) is { } next)
            {
                i = next;
                continue;
            }

            var kind = tokens[i].Kind;
            if (Parser.IsIdentifier(kind) || Parser.IsHardKeyword(kind))
                return i;

            i = bracketEnds[i] ?? i + 1;
            if (i < tokens.Length && tokens[i - 1].IsLastOnLineBefore(tokens[i]))
                return tokens.Length;
        }

        return i;
    }

    /// <summary>
    /// Gets the index after the annotation at <paramref name="start"/>, or <see langword="null"/> when there is
    /// none. Without its <c>]</c>, an annotation in brackets is none, and arguments without their <c>)</c> are
    /// not part of one. <paramref name="bracketEnds"/> are those of <see cref="EndsOfBrackets"/>.
    /// </summary>
    private static int? PastAnnotation(ReadOnlySpan<Token> tokens, int start, int?[] bracketEnds)
    {
        if (tokens[start].Kind == TokenKind.OpenBracket)
            return bracketEnds[start];
        if (tokens[start].Kind != TokenKind.At || start + 1 == tokens.Length || !Parser.IsIdentifier(tokens[start + 1].Kind))
            return null;

        var end = PastType(tokens, start + 1) ?? start + 2;
        return end < tokens.Length && tokens[end].Kind == TokenKind.OpenParen && !tokens[end - 1].IsLastOnLineBefore(tokens[end])
            ? bracketEnds[end] ?? end
            : end;
    }

    /// <summary>
    /// Gets, at the index of each token in <paramref name="tokens"/> that opens a bracket, braces, a string or an
    /// interpolation, the index after the one that closes it, and <see langword="null"/> at that of any other token and
    /// of one that nothing closes. A <c>)</c> or <c>]</c> closes nothing outside the braces it is in. They are all
    /// found at once, so that the time stays linear.
    /// </summary>
    private static int?[] EndsOfBrackets(ReadOnlySpan<Token> tokens)
    {
        var ends = new int?[tokens.Length];
        Stack<int> open = [];
        for (var i = 0; i < tokens.Length; i++)
        {
            var kind = tokens[i].Kind;
            if (Parser.CloserOf(kind) is not null)
            {
                open.Push(i);
                continue;
            }

            if (kind is not (TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace or TokenKind.StringEnd or TokenKind.InterpolationEnd))
                continue;

            // A '}' leaves the brackets in its braces open, and the end of a string or an interpolation everything in it.
            while (open.TryPeek(out var inner) && !IsClosedBy(tokens[inner].Kind, kind)
                && (kind is TokenKind.StringEnd or TokenKind.InterpolationEnd || (kind == TokenKind.CloseBrace && IsBracket(tokens[inner].Kind))))
                open.Pop();
            if (open.TryPeek(out var start) && IsClosedBy(tokens[start].Kind, kind))
                ends[open.Pop()] = i + 1;
        }

        return ends;

        static bool IsBracket(TokenKind kind) => kind is TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.QuestionOpenBracket;

        static bool IsClosedBy(TokenKind opener, TokenKind closer)
            => IsBracket(opener) ? closer is TokenKind.CloseParen or TokenKind.CloseBracket : Parser.CloserOf(opener) == closer;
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
    /// <c>infix And (b)</c> may be a call in an expression too. The name can have the interface before it that a
    /// member implements explicitly, as in <c>override A.F()</c>, and is then the name of that.</item>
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
            ? HasDeclarationAfterName(tokens, first) || HasDeclarationAfterDottedName(tokens[..EndOfLine(tokens, first)], first)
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
    /// Gets what <see cref="HasDeclarationAfterName"/> does for the last name after the one at <paramref name="index"/> and
    /// a dot, as the <c>F</c> in <c>A.F()</c>, if there is one.
    /// </summary>
    private static bool HasDeclarationAfterDottedName(ReadOnlySpan<Token> tokens, int index)
        => LastOfDottedName(tokens, index) is var last && last != index && HasDeclarationAfterName(tokens, last);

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
    /// Gets the names of a declaration without a keyword (<see cref="NamesOf"/>), the last of which counts as declared
    /// whatever it names (<see cref="RowName.IsDeclared"/>).
    /// </summary>
    private static ImmutableArray<RowName> NamesWithoutKeyword(ReadOnlySpan<Token> tokens, List<int> row)
    {
        var names = NamesOf(tokens, row, mayHaveTypeParameters: false);
        return names.SetItem(names.Length - 1, names[^1] with { IsDeclared = true });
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
    /// Reads what follows the name at <paramref name="name"/> in <paramref name="tokens"/>, those of a <c>let</c> or <c>var</c>:
    /// <list type="bullet">
    /// <item>Whether it has a value: a <c>=</c> outside any brackets and before the accessors. A later one, or one inside brackets,
    /// belongs to an accessor or a parameter. After a <c>by</c> that starts a line, the <c>=</c> assigns to a variable of that
    /// name.</item>
    /// <item>Where its first accessor starts, if it has one: a <c>get</c> or <c>set</c> outside any brackets. Without a <c>(</c>, it is
    /// none where the type is due, as in <c>let X get = 1</c>. In a value, it is a name unless an expression may end before it, and
    /// after a <c>by</c> it always is.</item>
    /// </list>
    /// </summary>
    private static (bool HasValue, int? AccessorsStart) ReadAfterName(ImmutableArray<Token> tokens, int name)
    {
        var depth = 0;
        bool? hasValue = null;
        for (var i = name + 1; i < tokens.Length; i++)
        {
            switch (tokens[i].Kind)
            {
                // What the property delegates to, as in 'let X: Int by get(1)'.
                case TokenKind.GetKeyword or TokenKind.SetKeyword when depth == 0 && i > name + 1 && tokens[i - 1].Kind == TokenKind.ByKeyword:
                    hasValue ??= false;
                    break;
                case TokenKind.GetKeyword or TokenKind.SetKeyword
                    when depth == 0
                        && (hasValue is true
                            ? Parser.IsModifier(tokens[i - 1].Kind) || Parser.MayEndHeaderPart(tokens.AsSpan(), i - 1)
                            : i > name + 1 && tokens[i - 1].Kind != TokenKind.Colon
                                || i + 1 < tokens.Length && tokens[i + 1].Kind == TokenKind.OpenParen):
                    return (hasValue is true, tokens[i].Span.Start);
                case TokenKind.ByKeyword when depth == 0 && tokens[i - 1].IsLastOnLineBefore(tokens[i]):
                    hasValue ??= false;
                    break;
                case TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.OpenBrace:
                    depth++;
                    break;
                // One that closes nothing may be what broke the declaration.
                case TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace when depth > 0:
                    depth--;
                    break;
                case TokenKind.Equals when depth == 0:
                    hasValue ??= true;
                    break;
            }
        }

        return (hasValue is true, null);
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
    /// its row, unless it comes after a <c>:</c> or <c>-></c> (<see cref="RowName.IsAfterColon"/>). The last name of
    /// a declaration without a keyword (<see cref="RowName.IsDeclared"/>) always counts.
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
            if (!Names[i].IsOnlyType && Names[i].Token.Value is string name && (!areTypes[i] || isNextToType || isOnlyName || Names[i].IsDeclared))
                names.Add(name);
        }

        return names.Distinct();
    }

    /// <summary>
    /// Gets whether the declaration may declare <paramref name="name"/>.
    /// </summary>
    public bool MayDeclare(string name) => Names.Any(candidate => !candidate.IsOnlyType && name.Equals(candidate.Token.Value));
}
