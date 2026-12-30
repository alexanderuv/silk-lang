using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

internal sealed class InterpolatedStringExpression(
    Token stringStart,
    ImmutableArray<InterpolatedStringPart> parts,
    Token stringEnd) : Expression
{
    public Token StringStart { get; } = stringStart;
    public ImmutableArray<InterpolatedStringPart> Parts { get; } = parts;
    public Token StringEnd { get; } = stringEnd;

    public override TextSpan Span => TextSpan.FromBounds(StringStart.Span.Start, StringEnd.Span.End);

    public override string Description => "interpolated string";
}

internal abstract class InterpolatedStringPart : SyntaxNode
{
}

internal sealed class InterpolatedStringText(Token textToken) : InterpolatedStringPart
{
    public Token TextToken { get; } = textToken;
    public string Text => TextToken.Value as string ?? string.Empty;

    public override TextSpan Span => TextToken.Span;

    public override string Description => "string text";
}

internal sealed class InterpolatedStringInterpolation(
    Token? interpolationStart,
    Expression expression,
    Token? interpolationEnd) : InterpolatedStringPart
{
    public Token? InterpolationStart { get; } = interpolationStart;
    public Expression Expression { get; } = expression;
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

    public override string Description => "string interpolation";
}
