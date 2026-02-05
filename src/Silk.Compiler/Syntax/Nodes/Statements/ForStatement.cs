using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a for loop statement.
/// </summary>
public sealed class ForStatement : Statement
{
    public ForStatement(
        Token? label,
        Token? atToken,
        Token forKeyword,
        Token openParen,
        Token variableName,
        Token? colon,
        TypeSyntax? variableType,
        Token inKeyword,
        Expression iterable,
        Token closeParen,
        Block body)
    {
        Label = label;
        AtToken = atToken;
        ForKeyword = forKeyword;
        OpenParen = openParen;
        VariableName = variableName;
        Colon = colon;
        VariableType = variableType;
        InKeyword = inKeyword;
        Iterable = iterable;
        CloseParen = closeParen;
        Body = body;
    }

    public Token? Label { get; }
    public Token? AtToken { get; }
    public Token ForKeyword { get; }
    public Token OpenParen { get; }
    public Token VariableName { get; }
    public Token? Colon { get; }
    public TypeSyntax? VariableType { get; }
    public Token InKeyword { get; }
    public Expression Iterable { get; }
    public Token CloseParen { get; }
    public Block Body { get; }

    public override TextSpan Span
    {
        get
        {
            var start = Label?.Span.Start ?? ForKeyword.Span.Start;
            return TextSpan.FromBounds(start, Body.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (VariableType != null)
                yield return VariableType;
            yield return Iterable;
            yield return Body;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitForStatement(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitForStatement(this);
}
