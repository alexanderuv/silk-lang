using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a do-while loop statement (do { ... } while condition).
/// </summary>
internal sealed class DoWhileStatement(
    Token? label,
    Token? atToken,
    Token doKeyword,
    Block body,
    Token whileKeyword,
    Expression condition) : Statement
{
    public Token? Label { get; } = label;
    public Token? AtToken { get; } = atToken;
    public Token DoKeyword { get; } = doKeyword;
    public Block Body { get; } = body;
    public Token WhileKeyword { get; } = whileKeyword;
    public Expression Condition { get; } = condition;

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

    public override string Description => "'do'-'while' loop";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitDoWhileStatement(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitDoWhileStatement(this);
}
