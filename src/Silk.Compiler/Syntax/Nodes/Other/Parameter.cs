using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

internal sealed class Parameter(
    Modifier? varargModifier,
    Token name,
    Token colon,
    Modifier? refModifier,
    TypeSyntax type,
    Token? equalsToken,
    Expression? defaultValue) : SyntaxNode
{
    public Modifier? VarargModifier { get; } = varargModifier;
    public Token Name { get; } = name;
    public Token Colon { get; } = colon;

    public Modifier? RefModifier { get; } = refModifier;
    public TypeSyntax Type { get; } = type;
    public Token? EqualsToken { get; } = equalsToken;
    public Expression? DefaultValue { get; } = defaultValue;

    public override TextSpan Span
    {
        get
        {
            var start = VarargModifier?.Span.Start ?? Name.Span.Start;
            var end = DefaultValue?.Span.End ?? Type.Span.End;
            return TextSpan.FromBounds(start, end);
        }
    }

    public override string Description => "parameter";
}
