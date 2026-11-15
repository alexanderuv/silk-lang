using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a literal value (integer, string, boolean, null, etc.).
/// </summary>
internal sealed class LiteralExpression(Token token, LiteralKind kind, object? value) : Expression
{
    public Token Token { get; } = token;
    public LiteralKind Kind { get; } = kind;
    public object? Value { get; } = value;

    public override TextSpan Span => Token.Span;
    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "literal";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitLiteralExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitLiteralExpression(this);
}
