using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an identifier reference, which may have type arguments (e.g., x, List&lt;Int&gt;).
/// </summary>
internal sealed class IdentifierExpression(Token identifier, TypeArgumentList? typeArguments) : Expression
{
    public Token Identifier { get; } = identifier;

    /// <summary>Gets the type arguments written after the name (rule 5.5.12), if any.</summary>
    public TypeArgumentList? TypeArguments { get; } = typeArguments;
    public string Name => Identifier.Value as string ?? string.Empty;

    public override TextSpan Span => TextSpan.FromBounds(Identifier.Span.Start, TypeArguments?.Span.End ?? Identifier.Span.End);

    public override string Description => "name";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitIdentifierExpression(this);
}
