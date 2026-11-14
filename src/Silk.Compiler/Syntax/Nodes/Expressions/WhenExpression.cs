using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a when expression (pattern matching).
/// </summary>
internal sealed class WhenExpression : Expression
{
    public WhenExpression(Token whenKeyword, Expression? subject, Token openBrace, ImmutableArray<WhenEntry> entries, Token closeBrace)
    {
        WhenKeyword = whenKeyword;
        Subject = subject;
        OpenBrace = openBrace;
        Entries = entries;
        CloseBrace = closeBrace;
    }

    public Token WhenKeyword { get; }
    public Expression? Subject { get; }
    public Token OpenBrace { get; }
    public ImmutableArray<WhenEntry> Entries { get; }
    public Token CloseBrace { get; }

    public override TextSpan Span => TextSpan.FromBounds(WhenKeyword.Span.Start, CloseBrace.Span.End);

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (Subject != null)
                yield return Subject;
            foreach (var entry in Entries)
                yield return entry;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitWhenExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitWhenExpression(this);
}

/// <summary>
/// Represents a single entry in a when expression.
/// </summary>
internal sealed class WhenEntry : SyntaxNode
{
    public WhenEntry(ImmutableArray<WhenCondition> conditions, Token arrow, SyntaxNode body, bool isElse, Token? elseKeyword)
    {
        Conditions = conditions;
        Arrow = arrow;
        Body = body;
        IsElse = isElse;
        ElseKeyword = elseKeyword;
    }

    public ImmutableArray<WhenCondition> Conditions { get; }
    public Token Arrow { get; }
    public SyntaxNode Body { get; }
    public bool IsElse { get; }
    public Token? ElseKeyword { get; }

    public override TextSpan Span
    {
        get
        {
            var start = IsElse ? ElseKeyword!.Value.Span.Start : Conditions[0].Span.Start;
            return TextSpan.FromBounds(start, Body.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var condition in Conditions)
                yield return condition;
            yield return Body;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitWhenEntry(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitWhenEntry(this);
}
