using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

internal sealed class AsExpression(
    Expression expression,
    Token asKeyword,
    Token? questionToken,
    TypeSyntax type) : Expression
{
    public Expression Expression { get; } = expression;
    public Token AsKeyword { get; } = asKeyword;
    public Token? QuestionToken { get; } = questionToken;
    public TypeSyntax Type { get; } = type;
    public bool IsSafe => QuestionToken.HasValue;

    public override TextSpan Span => TextSpan.FromBounds(Expression.Span.Start, Type.Span.End);

    public override string Description => IsSafe ? "'as?' cast" : "'as' cast";
}
