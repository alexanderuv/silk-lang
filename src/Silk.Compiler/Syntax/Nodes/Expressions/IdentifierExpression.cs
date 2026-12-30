using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

internal sealed class IdentifierExpression(Token identifier, TypeArgumentList? typeArguments) : Expression
{
    public Token Identifier { get; } = identifier;

    public TypeArgumentList? TypeArguments { get; } = typeArguments;
    public string Name => Identifier.Value as string ?? string.Empty;

    public override TextSpan Span => TextSpan.FromBounds(Identifier.Span.Start, TypeArguments?.Span.End ?? Identifier.Span.End);

    public override string Description => "name";
}
