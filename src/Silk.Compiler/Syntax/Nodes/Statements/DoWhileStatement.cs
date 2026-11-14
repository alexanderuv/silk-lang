using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a do-while loop statement (do { ... } while condition).
/// </summary>
internal sealed class DoWhileStatement : Expression
{
    public DoWhileStatement(Token? label, Token? atToken, Token doKeyword, Block body, Token whileKeyword, Expression condition)
    {
        Label = label;
        AtToken = atToken;
        DoKeyword = doKeyword;
        Body = body;
        WhileKeyword = whileKeyword;
        Condition = condition;
    }

    public Token? Label { get; }
    public Token? AtToken { get; }
    public Token DoKeyword { get; }
    public Block Body { get; }
    public Token WhileKeyword { get; }
    public Expression Condition { get; }

    public override TextSpan Span
    {
        get
        {
            var start = Label?.Span.Start ?? DoKeyword.Span.Start;
            return TextSpan.FromBounds(start, Condition.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            yield return Body;
            yield return Condition;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitDoWhileStatement(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitDoWhileStatement(this);
}
