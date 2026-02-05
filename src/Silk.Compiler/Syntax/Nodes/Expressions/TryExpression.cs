using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a try expression with catch and finally clauses.
/// </summary>
public sealed class TryExpression : Expression
{
    public TryExpression(Token tryKeyword, Block body, ImmutableArray<CatchClause> catchClauses, FinallyClause? finallyClause)
    {
        TryKeyword = tryKeyword;
        Body = body;
        CatchClauses = catchClauses;
        FinallyClause = finallyClause;
    }

    public Token TryKeyword { get; }
    public Block Body { get; }
    public ImmutableArray<CatchClause> CatchClauses { get; }
    public FinallyClause? FinallyClause { get; }

    public override TextSpan Span
    {
        get
        {
            var end = FinallyClause?.Span.End ??
                      (CatchClauses.Length > 0 ? CatchClauses[^1].Span.End : Body.Span.End);
            return TextSpan.FromBounds(TryKeyword.Span.Start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            yield return Body;
            foreach (var clause in CatchClauses)
                yield return clause;
            if (FinallyClause != null)
                yield return FinallyClause;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTryExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitTryExpression(this);
}

/// <summary>
/// Represents a catch clause in a try expression.
/// </summary>
public sealed class CatchClause : SyntaxNode
{
    public CatchClause(Token catchKeyword, Token? openParen, Token? name, Token? colon, TypeSyntax? exceptionType, Token? closeParen, Block body)
    {
        CatchKeyword = catchKeyword;
        OpenParen = openParen;
        Name = name;
        Colon = colon;
        ExceptionType = exceptionType;
        CloseParen = closeParen;
        Body = body;
    }

    public Token CatchKeyword { get; }
    public Token? OpenParen { get; }
    public Token? Name { get; }
    public Token? Colon { get; }
    public TypeSyntax? ExceptionType { get; }
    public Token? CloseParen { get; }
    public Block Body { get; }

    public override TextSpan Span => TextSpan.FromBounds(CatchKeyword.Span.Start, Body.Span.End);

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (ExceptionType != null)
                yield return ExceptionType;
            yield return Body;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitCatchClause(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitCatchClause(this);
}

/// <summary>
/// Represents a finally clause in a try expression.
/// </summary>
public sealed class FinallyClause : SyntaxNode
{
    public FinallyClause(Token finallyKeyword, Block body)
    {
        FinallyKeyword = finallyKeyword;
        Body = body;
    }

    public Token FinallyKeyword { get; }
    public Block Body { get; }

    public override TextSpan Span => TextSpan.FromBounds(FinallyKeyword.Span.Start, Body.Span.End);
    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Body };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitFinallyClause(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitFinallyClause(this);
}
