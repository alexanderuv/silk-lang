using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a unary operation (e.g., -x, !y, x++).
/// </summary>
internal sealed class UnaryExpression : Expression
{
    public UnaryExpression(UnaryOperatorKind kind, Expression operand, ImmutableArray<Token> operatorTokens, bool isPostfix)
    {
        Kind = kind;
        Operand = operand;
        OperatorTokens = operatorTokens;
        IsPostfix = isPostfix;
    }

    public UnaryOperatorKind Kind { get; }
    public Expression Operand { get; }
    public ImmutableArray<Token> OperatorTokens { get; }
    public bool IsPostfix { get; }
    public bool IsPrefix => !IsPostfix;

    public override TextSpan Span
    {
        get
        {
            if (IsPostfix)
                return TextSpan.FromBounds(Operand.Span.Start, OperatorTokens[^1].Span.End);
            return TextSpan.FromBounds(OperatorTokens[0].Span.Start, Operand.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Operand };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitUnaryExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitUnaryExpression(this);
}
