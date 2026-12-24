using System.Collections.Immutable;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The declaration or type member an abandoned construct started, read from its tokens: the declaration
/// keyword after any modifiers, misplaced parameter modifiers included, and the name it
/// declares if the parser got that far.
/// </summary>
/// <param name="Keyword">
/// The keyword, such as <c>func</c>, <c>let</c> or <c>init</c>. A declaration that has only modifiers, as in
/// <c>public Int Count = 5</c>, counts as a <c>func</c> when a <c>(</c> or <c>&lt;</c> follows its name, and
/// as a <c>var</c> otherwise. Of several keywords it is the last, but <c>func let F()</c> counts as a <c>func</c>.
/// </param>
/// <param name="Name">
/// The declared name, or <see langword="null"/> when there is none where it is due. After a type that can be
/// no name, as in <c>let Int? Count</c> or <c>func List&lt;Int&gt; F()</c>, it is the name that follows the type.
/// With a <paramref name="NameAfterType"/>, it is probably the type. An extension function, as in
/// <c>func String.F()</c>, has none, because its name alone means nothing.
/// </param>
/// <param name="NameAfterType">
/// The name right after <paramref name="Name"/> on its line in a variable or function, as in
/// <c>let Int Count</c>. It is probably the declared one, but in <c>let Count Int</c> it is the type. In
/// <c>func F&lt;T&gt; Int</c>, where the <c>&lt;T&gt;</c> may be type parameters, it comes after them.
/// There is none in <c>func F System.Int32</c>, because a name with a dot after it is the type.
/// </param>
/// <param name="IsAssignable">
/// Whether an assignment to its name may be right: it is anything but a <c>let</c> with a value
/// (<see cref="HasValue"/>). A <c>func</c> may have been meant as a <c>var</c>, and with both <c>let</c> and
/// <c>var</c>, which one is right is not known.
/// </param>
internal readonly record struct AbandonedDeclaration(TokenKind Keyword, Token? Name, Token? NameAfterType, bool IsAssignable)
{
    /// <summary>
    /// Reads the declaration that <paramref name="tokens"/> start, or returns
    /// <see langword="null"/> when they start none.
    /// </summary>
    public static AbandonedDeclaration? From(ImmutableArray<Token> tokens)
    {
        var i = 0;
        while (i < tokens.Length
            && (Parser.IsModifier(tokens[i].Kind) || tokens[i].Kind is TokenKind.RefKeyword or TokenKind.VarargKeyword))
        {
            i++;
        }

        if (i == tokens.Length)
            return null;
        if (tokens[i].Kind is TokenKind.InitKeyword or TokenKind.SubscriptKeyword)
            return new AbandonedDeclaration(tokens[i].Kind, null, null, IsAssignable: true);
        if (!Parser.IsDeclarationKeyword(tokens[i].Kind))
        {
            if (!StartsWithoutKeyword(tokens.AsSpan(), i, out var afterType))
                return null;

            var keywordKind = IsFunctionName(tokens.AsSpan(), afterType) ? TokenKind.FuncKeyword : TokenKind.VarKeyword;
            return afterType == i + 1
                ? new AbandonedDeclaration(keywordKind, tokens[i], tokens[afterType], IsAssignable: true)
                : new AbandonedDeclaration(keywordKind, tokens[afterType], null, IsAssignable: true);
        }

        // Its name may come after other keywords, as in 'let var X'. Without one, a keyword where the
        // name is due, as in 'let class: Int', is the name: a member can be used by it.
        var keyword = i;
        var name = i + 1;
        while (name < tokens.Length && !Parser.IsIdentifier(tokens[name].Kind)
            && (Parser.IsModifier(tokens[name].Kind) || Parser.IsDeclarationKeyword(tokens[name].Kind)))
        {
            if (Parser.IsDeclarationKeyword(tokens[name].Kind))
                keyword = name;
            name++;
        }

        if (name == tokens.Length || !Parser.IsIdentifier(tokens[name].Kind))
            (keyword, name) = (i, i + 1);

        if (tokens[keyword].Kind is TokenKind.LetKeyword or TokenKind.VarKeyword
            && tokens[i..keyword].Any(static token => token.Kind == TokenKind.FuncKeyword)
            && IsFunctionName(tokens.AsSpan(), TryFindNameAfterType(tokens.AsSpan(), name, out var typed) ? typed : name))
        {
            while (tokens[keyword].Kind != TokenKind.FuncKeyword)
                keyword--;
        }

        int? nameAfterType = null;
        if (tokens[keyword].Kind is TokenKind.LetKeyword or TokenKind.VarKeyword or TokenKind.FuncKeyword
            && TryFindNameAfterType(tokens.AsSpan(), name, out var second)
            && (tokens[keyword].Kind == TokenKind.FuncKeyword || !StartsDelegation(tokens.AsSpan(), second)))
        {
            // The '<T>' in 'func F<T> Int = 1' may be the type parameters of F, whose '()' is missing.
            var mayBeTypeParameters = tokens[keyword].Kind == TokenKind.FuncKeyword
                && tokens[name + 1].Kind == TokenKind.LessThan
                && !IsFunctionName(tokens.AsSpan(), second);
            if (second == name + 1 || mayBeTypeParameters)
                nameAfterType = second;
            else
                name = second;
        }

        // An extension declares no name: the identifier after it is the type it extends, as is the one
        // before the dot in an extension function, also after a type, as in 'func Int String.F()'.
        var isExtension = tokens[keyword].Kind == TokenKind.ExtensionKeyword;
        if (tokens[keyword].Kind == TokenKind.FuncKeyword)
        {
            if (LastOfDottedName(tokens.AsSpan(), name) != name)
            {
                isExtension = true;
            }
            else if (nameAfterType is { } type && LastOfDottedName(tokens.AsSpan(), type) is var last && last != type)
            {
                // In 'func F System.Int32 { }', where no parameters follow, it is the return type of F.
                isExtension = HasParameters(tokens.AsSpan(), last);
                nameAfterType = null;
            }
        }

        var isNamed = name < tokens.Length && !isExtension
            && (Parser.IsIdentifier(tokens[name].Kind) || Parser.IsHardKeyword(tokens[name].Kind));
        var isAssignable = tokens[keyword].Kind != TokenKind.LetKeyword
            || tokens[i..keyword].Any(static token => token.Kind == TokenKind.VarKeyword)
            || !HasValue(tokens, name);
        return new AbandonedDeclaration(
            tokens[keyword].Kind,
            isNamed ? tokens[name] : null,
            nameAfterType is { } after ? tokens[after] : null,
            isAssignable);
    }

    /// <summary>
    /// Gets whether <paramref name="tokens"/> have a declaration without a keyword at <paramref name="type"/>,
    /// after its modifiers: a type and a name (<see cref="TryFindNameAfterType"/>), as in
    /// <c>public Int Count</c>. After an <c>infix</c>, which may be a name in an expression, as in
    /// <c>infix And b</c>, the name must be that of a function.
    /// </summary>
    public static bool StartsWithoutKeyword(ReadOnlySpan<Token> tokens, int type, out int name)
    {
        name = 0;
        return type > 0
            && Parser.IsModifier(tokens[type - 1].Kind)
            && TryFindNameAfterType(tokens, type, out name)
            && (tokens[type - 1].Kind != TokenKind.InfixKeyword || IsFunctionName(tokens, name));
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
    /// Finds the name that follows the type at <paramref name="type"/> on its line.
    /// </summary>
    private static bool TryFindNameAfterType(ReadOnlySpan<Token> tokens, int type, out int name)
    {
        name = 0;
        if (type >= tokens.Length || !Parser.IsIdentifier(tokens[type].Kind) || PastType(tokens, type) is not { } end
            || end >= tokens.Length || !Parser.IsIdentifier(tokens[end].Kind))
            return false;

        for (var i = type; i < end; i++)
        {
            if (tokens[i].IsLastOnLineBefore(tokens[i + 1]))
                return false;
        }

        name = end;
        return true;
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
                case TokenKind.Question:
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
                case TokenKind.GreaterThan or TokenKind.Minus or TokenKind.Comma or TokenKind.Dot
                    or TokenKind.Question or TokenKind.QuestionDot or TokenKind.QuestionOpenBracket
                    or TokenKind.OpenBracket or TokenKind.CloseBracket or TokenKind.OpenParen or TokenKind.CloseParen:
                case var kind when Parser.IsIdentifier(kind):
                    break;
                default:
                    return null;
            }
        }

        return null;
    }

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
    /// Gets the text of <see cref="Name"/>, or <see langword="null"/> when there is none.
    /// </summary>
    public string? NameText => Name?.Value as string;

    /// <summary>
    /// Gets the names that the declaration may declare: <see cref="Name"/> and <see cref="NameAfterType"/>,
    /// but not one that is a type, as <paramref name="isType"/> says, when the other is none.
    /// </summary>
    public IEnumerable<string> NamesUnless(Func<string, bool> isType)
    {
        if (NameText is not { } first)
            return [];
        if (NameAfterType?.Value is not string second || first == second)
            return [first];

        return (isType(first), isType(second)) switch
        {
            (true, false) => [second],
            (false, true) => [first],
            _ => [first, second],
        };
    }

    /// <summary>
    /// Gets whether the declaration may declare <paramref name="name"/>.
    /// </summary>
    public bool MayDeclare(string name) => name.Equals(Name?.Value) || name.Equals(NameAfterType?.Value);
}
