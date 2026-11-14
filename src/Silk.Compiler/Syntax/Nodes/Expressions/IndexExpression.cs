using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents indexer access (e.g., a[0], a?[0]).
/// </summary>
internal sealed class IndexExpression : Expression
{
    public IndexExpression(Expression target, Token? questionToken, Token openBracket, SeparatedList<Argument> arguments, Token closeBracket)
    {
        Target = target;
        QuestionToken = questionToken;
        OpenBracket = openBracket;
        Arguments = arguments;
        CloseBracket = closeBracket;
    }

    public Expression Target { get; }
    public Token? QuestionToken { get; }
    public Token OpenBracket { get; }
    public SeparatedList<Argument> Arguments { get; }
    public Token CloseBracket { get; }
    public bool IsSafeNavigation => QuestionToken.HasValue;

    public override TextSpan Span => TextSpan.FromBounds(Target.Span.Start, CloseBracket.Span.End);

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            yield return Target;
            foreach (var arg in Arguments)
                yield return arg;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitIndexExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitIndexExpression(this);
}
