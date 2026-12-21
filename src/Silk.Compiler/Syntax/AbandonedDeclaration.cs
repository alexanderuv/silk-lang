using System.Collections.Immutable;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>
/// The declaration an abandoned construct started, read from its tokens: the declaration
/// keyword after any modifiers, misplaced parameter modifiers included, and the name it
/// declares if the parser got that far.
/// </summary>
/// <param name="Keyword">The declaration keyword, such as <c>func</c> or <c>let</c>.</param>
/// <param name="Name">The declared name, or <see langword="null"/> when no identifier follows the keyword.</param>
internal readonly record struct AbandonedDeclaration(TokenKind Keyword, Token? Name)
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

        if (i == tokens.Length || !Parser.IsDeclarationKeyword(tokens[i].Kind))
            return null;

        // An extension declares no name: the identifier after it is the type it extends.
        var keyword = tokens[i].Kind;
        Token? name = keyword != TokenKind.ExtensionKeyword && i + 1 < tokens.Length && tokens[i + 1].Kind == TokenKind.Identifier
            ? tokens[i + 1]
            : null;
        return new AbandonedDeclaration(keyword, name);
    }

    /// <summary>
    /// Gets the declared name's text, or <see langword="null"/> when there is none.
    /// </summary>
    public string? NameText => Name?.Value as string;
}
