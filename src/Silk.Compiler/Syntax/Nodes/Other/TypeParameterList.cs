using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

internal sealed class TypeParameterList(
    Token lessThan,
    SeparatedList<TypeParameter> parameters,
    Token greaterThan) : SyntaxNode
{
    public Token LessThan { get; } = lessThan;
    public SeparatedList<TypeParameter> Parameters { get; } = parameters;
    public Token GreaterThan { get; } = greaterThan;

    public override TextSpan Span => TextSpan.FromBounds(LessThan.Span.Start, GreaterThan.Span.End);

    public override string Description => "type parameter list";
}
