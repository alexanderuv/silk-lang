using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a stackalloc expression.
/// </summary>
internal sealed class StackallocExpression : Expression
{
    public StackallocExpression(Token stackallocKeyword, TypeSyntax type, Token openBracket, Expression size, Token closeBracket)
    {
        StackallocKeyword = stackallocKeyword;
        Type = type;
        OpenBracket = openBracket;
        Size = size;
        CloseBracket = closeBracket;
    }

    public Token StackallocKeyword { get; }
    public TypeSyntax Type { get; }
    public Token OpenBracket { get; }
    public Expression Size { get; }
    public Token CloseBracket { get; }

    public override TextSpan Span => TextSpan.FromBounds(StackallocKeyword.Span.Start, CloseBracket.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Type, Size };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitStackallocExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitStackallocExpression(this);
}
