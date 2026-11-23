using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a when expression (pattern matching).
/// </summary>
internal sealed class WhenExpression(
    Token whenKeyword,
    Expression? subject,
    Token openBrace,
    ImmutableArray<WhenEntry> entries,
    ImmutableArray<Token> semicolons,
    Token closeBrace) : Expression
{
    public Token WhenKeyword { get; } = whenKeyword;
    public Expression? Subject { get; } = subject;
    public Token OpenBrace { get; } = openBrace;
    public ImmutableArray<WhenEntry> Entries { get; } = entries;

    /// <summary>
    /// Gets the <c>;</c> written after entries. An entry may also end at a newline or at
    /// the <c>}</c>, so there may be fewer than there are entries.
    /// </summary>
    public ImmutableArray<Token> Semicolons { get; } = semicolons;

    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span => TextSpan.FromBounds(WhenKeyword.Span.Start, CloseBrace.Span.End);

    public override string Description => "'when' expression";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitWhenExpression(this);
}

/// <summary>
/// Represents a single entry in a when expression.
/// </summary>
internal sealed class WhenEntry(
    SeparatedList<WhenCondition> conditions,
    ImmutableArray<Token> arrowTokens,
    SyntaxNode body,
    bool isElse,
    Token? elseKeyword) : SyntaxNode
{
    /// <summary>
    /// Gets the entry's conditions and the commas between them; empty for an <c>else</c> entry.
    /// </summary>
    public SeparatedList<WhenCondition> Conditions { get; } = conditions;

    /// <summary>
    /// Gets the <c>-</c> and <c>&gt;</c> that spell the entry's <c>-&gt;</c>.
    /// </summary>
    public ImmutableArray<Token> ArrowTokens { get; } = arrowTokens;

    /// <summary>
    /// Gets the entry's body: a <c>Block</c>, an <see cref="Expression"/> (an expression
    /// statement's expression, unwrapped), or another <c>Statement</c> such as an
    /// assignment, a loop or a local.
    /// </summary>
    public SyntaxNode Body { get; } = body;

    public bool IsElse { get; } = isElse;
    public Token? ElseKeyword { get; } = elseKeyword;

    public override TextSpan Span
    {
        get
        {
            var start = ElseKeyword?.Span.Start ?? Conditions[0].Span.Start;
            return TextSpan.FromBounds(start, Body.Span.End);
        }
    }

    public override string Description => "'when' entry";

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitWhenEntry(this);
}
