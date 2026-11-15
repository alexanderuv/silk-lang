using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents indexer access (e.g., a[0], a?[0]).
/// </summary>
internal sealed class IndexExpression(
    Expression target,
    Token openBracket,
    SeparatedList<Argument> arguments,
    Token closeBracket) : Expression
{
    public Expression Target { get; } = target;

    /// <summary>Gets the <c>[</c> or <c>?[</c> token.</summary>
    public Token OpenBracket { get; } = openBracket;
    public SeparatedList<Argument> Arguments { get; } = arguments;
    public Token CloseBracket { get; } = closeBracket;
    public bool IsSafeNavigation => OpenBracket.Kind == TokenKind.QuestionOpenBracket;

    public override TextSpan Span => TextSpan.FromBounds(Target.Span.Start, CloseBracket.Span.End);

    public override string Description => "index access";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitIndexExpression(this);
}
