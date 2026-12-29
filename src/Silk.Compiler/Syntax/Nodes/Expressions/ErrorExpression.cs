using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an abandoned statement, or the rest of a line skipped after a statement,
/// as the expression of an expression statement; or an expression parsed on its own that
/// failed. It also stands for a member after a missing <c>}</c>, which is read as a statement, and
/// for a condition, or what a loop iterates over, that is unknown because other text follows it
/// where a <c>{</c> is missing, as in <c>if a and b</c>.
/// </summary>
internal sealed class ErrorExpression(TextSpan span, string message, ImmutableArray<Token> skippedTokens, bool followsStatement = false) : Expression
{
    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;

    /// <summary>
    /// Gets the tokens the abandoned construct consumed and skipped.
    /// </summary>
    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    /// <summary>
    /// Gets whether this is the text after a statement on its line, without a separator, which may be meant as a part of that statement.
    /// </summary>
    public bool FollowsStatement { get; } = followsStatement;

    /// <summary>
    /// Gets the declaration the abandoned statement started, also in brackets or without a keyword of Silk, if it started one.
    /// </summary>
    public AbandonedDeclaration? Declaration => AbandonedDeclaration.FromStatement(SkippedTokens);

    /// <summary>
    /// Gets whether this is a broken statement, and not only text that cannot start one, such as a
    /// stray <c>)</c> or an <c>init</c>, which declares something only in a type.
    /// </summary>
    public bool StartsStatement => SkippedTokens is [{ Kind: var first }, ..]
        && (Parser.IsIdentifier(first) || Parser.IsExpressionStart(first)
            || Declaration is { Keyword: not (TokenKind.InitKeyword or TokenKind.SubscriptKeyword) });

    public override string Description => "invalid expression";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitErrorExpression(this);
}
