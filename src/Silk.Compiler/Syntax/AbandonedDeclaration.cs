using System.Collections.Immutable;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The declaration or type member an abandoned construct started, read from its tokens: the declaration
/// keyword after any modifiers, misplaced parameter modifiers included, and the name it
/// declares if the parser got that far.
/// </summary>
/// <param name="Keyword">The keyword, such as <c>func</c>, <c>let</c> or <c>init</c>.</param>
/// <param name="Name">The declared name, or <see langword="null"/> when there is none where it is due.</param>
/// <param name="IsAssignable">
/// Whether an assignment to its name may be right: it is anything but a <c>let</c> with a value
/// (<see cref="HasValue"/>). A <c>func</c> may have been meant as a <c>var</c>.
/// </param>
internal readonly record struct AbandonedDeclaration(TokenKind Keyword, Token? Name, bool IsAssignable)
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
            return new AbandonedDeclaration(tokens[i].Kind, null, IsAssignable: true);
        if (!Parser.IsDeclarationKeyword(tokens[i].Kind))
            return null;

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

        // An extension declares no name: the identifier after it is the type it extends.
        var isNamed = name < tokens.Length && tokens[keyword].Kind != TokenKind.ExtensionKeyword
            && (Parser.IsIdentifier(tokens[name].Kind) || Parser.IsHardKeyword(tokens[name].Kind));
        var isAssignable = tokens[keyword].Kind != TokenKind.LetKeyword || !HasValue(tokens, name);
        return new AbandonedDeclaration(tokens[keyword].Kind, isNamed ? tokens[name] : null, isAssignable);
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
    /// Gets the declared name's text, or <see langword="null"/> when there is none.
    /// </summary>
    public string? NameText => Name?.Value as string;
}
