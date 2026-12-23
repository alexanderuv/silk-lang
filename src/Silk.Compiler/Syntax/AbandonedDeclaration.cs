using System.Collections.Immutable;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The declaration or type member an abandoned construct started, read from its tokens: the declaration
/// keyword after any modifiers, misplaced parameter modifiers included, and the name it
/// declares if the parser got that far.
/// </summary>
/// <param name="Keyword">
/// The keyword, such as <c>func</c>, <c>let</c> or <c>init</c>. It is <c>init</c> or <c>subscript</c> also in
/// <c>func init(</c> and <c>func subscript(</c>, which are most likely meant to declare those.
/// </param>
/// <param name="Name">The declared name, or <see langword="null"/> when there is none where it is due.</param>
/// <param name="IsAssignable">Whether an assignment to it may be right: it is a <c>var</c>, or a <c>let</c> with no <c>=</c>.</param>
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
            return new AbandonedDeclaration(tokens[i].Kind, null, IsAssignable: false);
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
        var isAssignable = tokens[keyword].Kind == TokenKind.VarKeyword
            || (tokens[keyword].Kind == TokenKind.LetKeyword && !tokens.Any(static token => token.Kind == TokenKind.Equals));
        var isMeantAsItsName = isNamed && tokens[name].Kind is TokenKind.InitKeyword or TokenKind.SubscriptKeyword
            && (tokens[keyword].Kind == TokenKind.FuncKeyword || name + 1 < tokens.Length && tokens[name + 1].Kind == TokenKind.OpenParen);
        return new AbandonedDeclaration(tokens[isMeantAsItsName ? name : keyword].Kind, isNamed ? tokens[name] : null, isAssignable);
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
