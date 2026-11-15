using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents a stackalloc expression.
/// </summary>
internal sealed class StackallocExpression(
    Token stackallocKeyword,
    TypeSyntax type,
    Token openBracket,
    Expression size,
    ErrorNode? skipped,
    Token closeBracket) : Expression
{
    public Token StackallocKeyword { get; } = stackallocKeyword;
    public TypeSyntax Type { get; } = type;
    public Token OpenBracket { get; } = openBracket;
    public Expression Size { get; } = size;

    /// <summary>
    /// Gets the tokens recovery skipped before the closer, as one error node, or
    /// <see langword="null"/> when none were skipped.
    /// </summary>
    public ErrorNode? Skipped { get; } = skipped;

    public Token CloseBracket { get; } = closeBracket;

    public override TextSpan Span => TextSpan.FromBounds(StackallocKeyword.Span.Start, CloseBracket.Span.End);
    public override IEnumerable<SyntaxNode> Children => [Type, Size];

    public override string Description => "'stackalloc' expression";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitStackallocExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitStackallocExpression(this);
}
