using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a try expression with catch and finally clauses.
/// </summary>
internal sealed class TryExpression(
    Token tryKeyword,
    Block body,
    ImmutableArray<CatchClause> catchClauses,
    FinallyClause? finallyClause,
    ImmutableArray<FinallyClause> repeatedFinallyClauses) : Expression
{
    public Token TryKeyword { get; } = tryKeyword;
    public Block Body { get; } = body;
    public ImmutableArray<CatchClause> CatchClauses { get; } = catchClauses;
    public FinallyClause? FinallyClause { get; } = finallyClause;

    /// <summary>
    /// Gets the clauses after the first <c>finally</c> that are another one, which has been reported.
    /// </summary>
    public ImmutableArray<FinallyClause> RepeatedFinallyClauses { get; } = repeatedFinallyClauses;

    public override TextSpan Span
    {
        get
        {
            // A 'catch' after the 'finally' has been reported.
            var end = CatchClauses.Length > 0 ? CatchClauses[^1].Span.End : Body.Span.End;
            var last = RepeatedFinallyClauses.Length > 0 ? RepeatedFinallyClauses[^1] : FinallyClause;
            return TextSpan.FromBounds(TryKeyword.Span.Start, Math.Max(end, last?.Span.End ?? 0));
        }
    }

    public override string Description => "'try' expression";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitTryExpression(this);
}

/// <summary>
/// Represents a catch clause in a try expression.
/// </summary>
internal sealed class CatchClause(
    Token catchKeyword,
    Token? name,
    Token? colon,
    TypeSyntax? exceptionType,
    Block body) : SyntaxNode
{
    public Token CatchKeyword { get; } = catchKeyword;
    public Token? Name { get; } = name;
    public Token? Colon { get; } = colon;
    public TypeSyntax? ExceptionType { get; } = exceptionType;
    public Block Body { get; } = body;

    public override TextSpan Span => TextSpan.FromBounds(CatchKeyword.Span.Start, Body.Span.End);

    public override string Description => "'catch' clause";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitCatchClause(this);
}

/// <summary>
/// Represents a finally clause in a try expression.
/// </summary>
internal sealed class FinallyClause(Token finallyKeyword, Block body) : SyntaxNode
{
    public Token FinallyKeyword { get; } = finallyKeyword;
    public Block Body { get; } = body;

    public override TextSpan Span => TextSpan.FromBounds(FinallyKeyword.Span.Start, Body.Span.End);

    public override string Description => "'finally' clause";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitFinallyClause(this);
}
