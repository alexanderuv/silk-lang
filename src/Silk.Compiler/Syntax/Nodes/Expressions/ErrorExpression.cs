using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an error in expression parsing: the tokens recovery skipped, and any
/// expression parsed before them.
/// </summary>
internal sealed class ErrorExpression(
    TextSpan span,
    string message,
    ImmutableArray<Token> skippedTokens,
    ImmutableArray<Expression> partialChildren = default) : Expression
{
    public override TextSpan Span { get; } = span;
    public string Message { get; } = message;
    public ImmutableArray<Token> SkippedTokens { get; } = skippedTokens;

    /// <summary>Gets the expressions parsed before the skipped tokens.</summary>
    public ImmutableArray<Expression> PartialChildren { get; } = partialChildren.IsDefault ? [] : partialChildren;

    public override IEnumerable<SyntaxNode> Children => PartialChildren;

    public override string Description => "invalid expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitErrorExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitErrorExpression(this);
}
