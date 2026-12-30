using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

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
    /// Gets the <c>;</c> after entries, of which there may be fewer than entries, because a newline also ends one.
    /// </summary>
    public ImmutableArray<Token> Semicolons { get; } = semicolons;

    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span => TextSpan.FromBounds(WhenKeyword.Span.Start, CloseBrace.Span.End);

    public override string Description => "'when' expression";
}

internal sealed class WhenEntry(
    SeparatedList<WhenCondition> conditions,
    ImmutableArray<Token> arrowTokens,
    SyntaxNode body,
    bool isElse,
    Token? elseKeyword) : SyntaxNode
{
    /// <summary>Gets the conditions, of which an <c>else</c> has none.</summary>
    public SeparatedList<WhenCondition> Conditions { get; } = conditions;

    public ImmutableArray<Token> ArrowTokens { get; } = arrowTokens;

    /// <summary>
    /// Gets a <see cref="Statements.Block"/>, an <see cref="Expression"/>, or a statement that is no expression, such
    /// as an assignment.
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
}
