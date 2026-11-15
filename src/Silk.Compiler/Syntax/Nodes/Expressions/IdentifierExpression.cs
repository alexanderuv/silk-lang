using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an identifier reference.
/// </summary>
internal sealed class IdentifierExpression(Token identifier) : Expression
{
    public Token Identifier { get; } = identifier;
    public string Name => Identifier.Value as string ?? string.Empty;

    public override TextSpan Span => Identifier.Span;

    public override string Description => "name";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitIdentifierExpression(this);
}
