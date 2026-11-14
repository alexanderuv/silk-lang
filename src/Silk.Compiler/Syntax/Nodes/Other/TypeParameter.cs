using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a type parameter in a generic declaration.
/// </summary>
internal sealed class TypeParameter : SyntaxNode
{
    public TypeParameter(Token? inKeyword, Token? outKeyword, Token name)
    {
        InKeyword = inKeyword;
        OutKeyword = outKeyword;
        Name = name;
    }

    public Token? InKeyword { get; }
    public Token? OutKeyword { get; }
    public Token Name { get; }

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

    public override IEnumerable<SyntaxNode> Children => Enumerable.Empty<SyntaxNode>();

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitTypeParameter(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitTypeParameter(this);
}
