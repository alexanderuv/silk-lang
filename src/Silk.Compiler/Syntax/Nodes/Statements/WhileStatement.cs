using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a while loop statement (while condition { ... }).
/// </summary>
internal sealed class WhileStatement : Expression
{
    public WhileStatement(Token? label, Token? atToken, Token whileKeyword, Expression condition, Block body)
    {
        Label = label;
        AtToken = atToken;
        WhileKeyword = whileKeyword;
        Condition = condition;
        Body = body;
    }

    public Token? Label { get; }
    public Token? AtToken { get; }
    public Token WhileKeyword { get; }
    public Expression Condition { get; }
    public Block Body { get; }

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

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitWhileStatement(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitWhileStatement(this);
}
