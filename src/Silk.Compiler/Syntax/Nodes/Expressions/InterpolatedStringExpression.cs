using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an interpolated string expression.
/// </summary>
internal sealed class InterpolatedStringExpression : Expression
{
    public InterpolatedStringExpression(Token stringStart, ImmutableArray<InterpolatedStringPart> parts, Token stringEnd)
    {
        StringStart = stringStart;
        Parts = parts;
        StringEnd = stringEnd;
    }

    public Token StringStart { get; }
    public ImmutableArray<InterpolatedStringPart> Parts { get; }
    public Token StringEnd { get; }

    public override TextSpan Span => TextSpan.FromBounds(StringStart.Span.Start, StringEnd.Span.End);

    public override IEnumerable<SyntaxNode> Children => Parts;

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInterpolatedStringExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitInterpolatedStringExpression(this);
}

/// <summary>
/// Base class for parts of an interpolated string.
/// </summary>
internal abstract class InterpolatedStringPart : SyntaxNode
{
}

/// <summary>
/// Represents a text portion of an interpolated string.
/// </summary>
internal sealed class InterpolatedStringText : InterpolatedStringPart
{
    public InterpolatedStringText(Token textToken)
    {
        TextToken = textToken;
    }

    public Token TextToken { get; }
    public string Text => TextToken.Value as string ?? string.Empty;

    public override TextSpan Span => TextToken.Span;
    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInterpolatedStringText(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitInterpolatedStringText(this);
}

/// <summary>
/// Represents an interpolation (expression) within an interpolated string.
/// </summary>
internal sealed class InterpolatedStringInterpolation : InterpolatedStringPart
{
    public InterpolatedStringInterpolation(Token? interpolationStart, Expression expression, Token? interpolationEnd)
    {
        InterpolationStart = interpolationStart;
        Expression = expression;
        InterpolationEnd = interpolationEnd;
    }

    public Token? InterpolationStart { get; }
    public Expression Expression { get; }
    public Token? InterpolationEnd { get; }

    public override TextSpan Span
    {
        get
        {
            var start = InterpolationStart?.Span.Start ?? Expression.Span.Start;
            var end = InterpolationEnd?.Span.End ?? Expression.Span.End;
            return TextSpan.FromBounds(start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => new SyntaxNode[] { Expression };

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInterpolatedStringInterpolation(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitInterpolatedStringInterpolation(this);
}
