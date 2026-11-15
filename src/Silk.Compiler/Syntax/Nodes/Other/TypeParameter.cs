using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a type parameter in a generic declaration.
/// </summary>
internal sealed class TypeParameter(Token? inKeyword, Token? outKeyword, Token name) : SyntaxNode
{
    public Token? InKeyword { get; } = inKeyword;
    public Token? OutKeyword { get; } = outKeyword;
    public Token Name { get; } = name;

    public bool IsContravariant => InKeyword.HasValue;
    public bool IsCovariant => OutKeyword.HasValue;

    public override TextSpan Span
    {
        get
        {
            var start = InKeyword?.Span.Start ?? OutKeyword?.Span.Start ?? Name.Span.Start;
            return TextSpan.FromBounds(start, Name.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children => [];

    public override string Description => "type parameter";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTypeParameter(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitTypeParameter(this);
}
