using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an interpolated string expression.
/// </summary>
internal sealed class InterpolatedStringExpression(
    Token stringStart,
    ImmutableArray<InterpolatedStringPart> parts,
    Token stringEnd) : Expression
{
    public Token StringStart { get; } = stringStart;
    public ImmutableArray<InterpolatedStringPart> Parts { get; } = parts;
    /// <summary>
    /// Gets the closing quote, which is a zero-width <see cref="Token.IsMissing"/> token when
    /// the string is unterminated.
    /// </summary>
    public Token StringEnd { get; } = stringEnd;

    public override TextSpan Span => TextSpan.FromBounds(StringStart.Span.Start, StringEnd.Span.End);

    public override IEnumerable<SyntaxNode> Children => Parts;

    public override string Description => "interpolated string";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInterpolatedStringExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitInterpolatedStringExpression(this);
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
internal sealed class InterpolatedStringText(Token textToken) : InterpolatedStringPart
{
    public Token TextToken { get; } = textToken;
    public string Text => TextToken.Value as string ?? string.Empty;

    public override TextSpan Span => TextToken.Span;
    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "string text";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInterpolatedStringText(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitInterpolatedStringText(this);
}

/// <summary>
/// Represents an interpolation (expression) within an interpolated string.
/// </summary>
internal sealed class InterpolatedStringInterpolation(
    Token? interpolationStart,
    Expression expression,
    Token? interpolationEnd) : InterpolatedStringPart
{
    /// <summary>
    /// Gets the <c>${</c> token, or null for a simple <c>$name</c> interpolation or for tokens
    /// recovery skipped in the string, whose <see cref="Expression"/> is then an
    /// <see cref="ErrorExpression"/>.
    /// </summary>
    public Token? InterpolationStart { get; } = interpolationStart;

    /// <summary>Gets the interpolated expression.</summary>
    public Expression Expression { get; } = expression;

    /// <summary>
    /// Gets the <c>}</c> token, which is a zero-width <see cref="Token.IsMissing"/> token when the
    /// source lacks it, or null when <see cref="InterpolationStart"/> is.
    /// </summary>
    public Token? InterpolationEnd { get; } = interpolationEnd;

    public override TextSpan Span
    {
        get
        {
            var start = InterpolationStart?.Span.Start ?? Expression.Span.Start;
            var end = InterpolationEnd?.Span.End ?? Expression.Span.End;
            return TextSpan.FromBounds(start, end);
        }
    }

    public override IEnumerable<SyntaxNode> Children => [Expression];

    public override string Description => "string interpolation";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitInterpolatedStringInterpolation(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitInterpolatedStringInterpolation(this);
}
