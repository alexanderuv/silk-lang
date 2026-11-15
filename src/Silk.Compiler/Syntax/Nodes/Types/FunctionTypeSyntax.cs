using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

/// <summary>
/// Represents a function type (e.g., (Int, Int) -> Int).
/// </summary>
internal sealed class FunctionTypeSyntax(
    TypeSyntax? receiverType,
    Token? receiverDot,
    Token openParen,
    SeparatedList<TypeSyntax> parameterTypes,
    Token closeParen,
    ImmutableArray<Token> arrowTokens,
    TypeSyntax returnType) : TypeSyntax
{
    public TypeSyntax? ReceiverType { get; } = receiverType;
    public Token? ReceiverDot { get; } = receiverDot;
    public Token OpenParen { get; } = openParen;
    public SeparatedList<TypeSyntax> ParameterTypes { get; } = parameterTypes;
    public Token CloseParen { get; } = closeParen;

    /// <summary>Gets the two tokens of the <c>-&gt;</c>.</summary>
    public ImmutableArray<Token> ArrowTokens { get; } = arrowTokens;

    public TypeSyntax ReturnType { get; } = returnType;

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
            if (ReceiverType is not null)
                yield return ReceiverType;
            foreach (var param in ParameterTypes.Nodes)
                yield return param;
            yield return ReturnType;
        }
    }

    public override string Description => "function type";

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitFunctionTypeSyntax(this);
    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitFunctionTypeSyntax(this);
}
