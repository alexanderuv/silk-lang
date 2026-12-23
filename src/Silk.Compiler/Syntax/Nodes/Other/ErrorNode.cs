using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents an abandoned declaration or type member, or a run of tokens that starts none.
/// </summary>
internal sealed class ErrorNode(
    TextSpan span,
    string message,
    ImmutableArray<Token> skippedTokens) : SyntaxNode
{
    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;

    /// <summary>
    /// Gets the tokens the abandoned construct consumed and skipped.
    /// </summary>
    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    /// <summary>
    /// Gets the declaration the abandoned construct started, if it started one.
    /// </summary>
    public AbandonedDeclaration? Declaration => AbandonedDeclaration.From(SkippedTokens);

    /// <summary>
    /// Gets whether the tokens may declare a constructor, for <see cref="TokenKind.InitKeyword"/>, or a
    /// subscript, for <see cref="TokenKind.SubscriptKeyword"/>: they start with the keyword, or have it
    /// later outside any braces, as in <c>func init()</c> or <c>func F init()</c>. With a <c>:</c> or
    /// <c>=</c> after it, or a <c>.</c> before it, a later one is a name.
    /// </summary>
    public bool MayDeclare(TokenKind keyword)
    {
        if (Declaration?.Keyword == keyword)
            return true;

        var depth = 0;
        for (var i = 0; i < SkippedTokens.Length; i++)
        {
            var kind = SkippedTokens[i].Kind;
            if (kind == TokenKind.OpenBrace)
                depth++;
            else if (kind == TokenKind.CloseBrace)
                depth--;
            else if (kind == keyword && depth == 0
                && (i == 0 || !Parser.IsMemberName(SkippedTokens[i - 1], SkippedTokens[i]))
                && (i + 1 == SkippedTokens.Length || SkippedTokens[i + 1].Kind is not (TokenKind.Colon or TokenKind.Equals)))
                return true;
        }

        return false;
    }

    public override string Description => "invalid syntax";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitErrorNode(this);
}
