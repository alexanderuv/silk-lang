using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Types;

internal sealed class SimpleTypeSyntax(Token name, TypeArgumentList? typeArguments) : TypeSyntax
{
    public Token Name { get; } = name;
    public TypeArgumentList? TypeArguments { get; } = typeArguments;

    /// <summary>Gets the name without type arguments, or an empty string if it is missing.</summary>
    public string Text => Name.Value as string ?? "";

    public override TextSpan Span
    {
        get
        {
            var end = TypeArguments?.Span.End ?? Name.Span.End;
            return TextSpan.FromBounds(Name.Span.Start, end);
        }
    }

    public override string Description => "type name";
}
