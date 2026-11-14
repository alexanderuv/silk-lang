using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a literal value (integer, string, boolean, null, etc.).
/// </summary>
internal sealed class LiteralExpression : Expression
{
    public LiteralExpression(Token token, LiteralKind kind, object? value)
    {
        Token = token;
        Kind = kind;
        Value = value;
    }

    public Token Token { get; }
    public LiteralKind Kind { get; }
    public object? Value { get; }

    public override TextSpan Span => Token.Span;
    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitLiteralExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitLiteralExpression(this);
}
