using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents an object literal expression.
/// </summary>
internal sealed class ObjectLiteralExpression : Expression
{
    public ObjectLiteralExpression(
        Token objectKeyword,
        Token? colon,
        SeparatedList<TypeSyntax> baseTypes,
        Token openBrace,
        ImmutableArray<SyntaxNode> members,
        Token closeBrace)
    {
        ObjectKeyword = objectKeyword;
        Colon = colon;
        BaseTypes = baseTypes;
        OpenBrace = openBrace;
        Members = members;
        CloseBrace = closeBrace;
    }

    public Token ObjectKeyword { get; }
    public Token? Colon { get; }
    public SeparatedList<TypeSyntax> BaseTypes { get; }
    public Token OpenBrace { get; }
    public ImmutableArray<SyntaxNode> Members { get; }
    public Token CloseBrace { get; }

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

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitObjectLiteralExpression(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitObjectLiteralExpression(this);
}
