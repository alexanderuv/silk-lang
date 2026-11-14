using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents a function type (e.g., (Int, Int) -> Int).
/// </summary>
internal sealed class FunctionTypeSyntax : TypeSyntax
{
    public FunctionTypeSyntax(
        TypeSyntax? receiverType,
        Token? receiverDot,
        Token openParen,
        SeparatedList<TypeSyntax> parameterTypes,
        Token closeParen,
        Token arrow,
        TypeSyntax returnType)
    {
        ReceiverType = receiverType;
        ReceiverDot = receiverDot;
        OpenParen = openParen;
        ParameterTypes = parameterTypes;
        CloseParen = closeParen;
        Arrow = arrow;
        ReturnType = returnType;
    }

    public TypeSyntax? ReceiverType { get; }
    public Token? ReceiverDot { get; }
    public Token OpenParen { get; }
    public SeparatedList<TypeSyntax> ParameterTypes { get; }
    public Token CloseParen { get; }
    public Token Arrow { get; }
    public TypeSyntax ReturnType { get; }

    public override TextSpan Span
    {
        get
        {
            var start = ReceiverType?.Span.Start ?? OpenParen.Span.Start;
            return TextSpan.FromBounds(start, ReturnType.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (ReceiverType != null)
                yield return ReceiverType;
            foreach (var param in ParameterTypes)
                yield return param;
            yield return ReturnType;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitFunctionTypeSyntax(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitFunctionTypeSyntax(this);
}
