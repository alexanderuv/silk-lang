using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a binary operator with its tokens.
/// </summary>
internal sealed class BinaryOperator(BinaryOperatorKind kind, TextSpan span, ImmutableArray<Token> tokens) : SyntaxNode
{
    public BinaryOperatorKind Kind { get; } = kind;
    public override TextSpan Span { get; } = span;
    public ImmutableArray<Token> Tokens { get; } = tokens;

    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "binary operator";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitBinaryOperator(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitBinaryOperator(this);
}
