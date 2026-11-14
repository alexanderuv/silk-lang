using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a binary operator with its tokens.
/// </summary>
internal sealed class BinaryOperator : SyntaxNode
{
    public BinaryOperator(BinaryOperatorKind kind, TextSpan span, ImmutableArray<Token> tokens)
    {
        Kind = kind;
        Span = span;
        Tokens = tokens;
    }

    public BinaryOperatorKind Kind { get; }
    public override TextSpan Span { get; }
    public ImmutableArray<Token> Tokens { get; }

    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitBinaryOperator(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitBinaryOperator(this);
}
