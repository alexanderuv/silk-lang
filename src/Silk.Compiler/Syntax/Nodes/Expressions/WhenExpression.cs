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
    ImmutableArray<Token> separators,
    Token closeBrace) : Expression
{
    public Token WhenKeyword { get; } = whenKeyword;
    public Expression? Subject { get; } = subject;
    public Token OpenBrace { get; } = openBrace;
    public ImmutableArray<WhenEntry> Entries { get; } = entries;

    /// <summary>Gets the <c>;</c> tokens that end entries, in source order.</summary>
    public ImmutableArray<Token> Separators { get; } = separators;

    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span => TextSpan.FromBounds(WhenKeyword.Span.Start, CloseBrace.Span.End);

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (Subject is not null)
                yield return Subject;
            foreach (var entry in Entries)
                yield return entry;
        }
    }

    public override string Description => "'when' expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitWhenExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitWhenExpression(this);
}

/// <summary>
/// Represents a single entry in a when expression.
/// </summary>
internal sealed class WhenEntry(
    ImmutableArray<WhenCondition> conditions,
    ImmutableArray<Token> commas,
    ImmutableArray<Token> arrowTokens,
    SyntaxNode body,
    bool isElse,
    Token? elseKeyword) : SyntaxNode
{
    public ImmutableArray<WhenCondition> Conditions { get; } = conditions;

    /// <summary>Gets the <c>,</c> tokens between the conditions.</summary>
    public ImmutableArray<Token> Commas { get; } = commas;

    /// <summary>Gets the two tokens of the <c>-&gt;</c>.</summary>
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

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var condition in Conditions)
                yield return condition;
            yield return Body;
        }
    }

    public override string Description => "'when' entry";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitWhenEntry(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitWhenEntry(this);
}
