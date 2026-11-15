using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an object literal expression.
/// </summary>
internal sealed class ObjectLiteralExpression(
    Token objectKeyword,
    Token? colon,
    SeparatedList<TypeSyntax> baseTypes,
    Token openBrace,
    ImmutableArray<SyntaxNode> members,
    Token closeBrace) : Expression
{
    public Token ObjectKeyword { get; } = objectKeyword;
    public Token? Colon { get; } = colon;
    public SeparatedList<TypeSyntax> BaseTypes { get; } = baseTypes;
    public Token OpenBrace { get; } = openBrace;
    public ImmutableArray<SyntaxNode> Members { get; } = members;
    public Token CloseBrace { get; } = closeBrace;

    public override TextSpan Span => TextSpan.FromBounds(ObjectKeyword.Span.Start, CloseBrace.Span.End);

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            foreach (var type in BaseTypes)
                yield return type;
            foreach (var member in Members)
                yield return member;
        }
    }

    public override string Description => "object literal";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitObjectLiteralExpression(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitObjectLiteralExpression(this);
}
