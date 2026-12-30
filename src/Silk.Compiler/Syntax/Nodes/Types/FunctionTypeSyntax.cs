using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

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

    public override string Description => "function type";
}
