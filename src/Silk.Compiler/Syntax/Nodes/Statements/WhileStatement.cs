using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a while loop statement (while condition { ... }).
/// </summary>
internal sealed class WhileStatement(
    Token? label,
    Token? atToken,
    Token whileKeyword,
    Expression condition,
    Block body) : Statement
{
    public Token? Label { get; } = label;
    public Token? AtToken { get; } = atToken;
    public Token WhileKeyword { get; } = whileKeyword;
    public Expression Condition { get; } = condition;
    public Block Body { get; } = body;

    public override TextSpan Span
    {
        get
        {
            var start = Label?.Span.Start ?? WhileKeyword.Span.Start;
            return TextSpan.FromBounds(start, Body.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            yield return Condition;
            yield return Body;
        }
    }

    public override string Description => "'while' loop";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitWhileStatement(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitWhileStatement(this);
}
