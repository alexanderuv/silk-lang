using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Other;

/// <summary>
/// Represents a function parameter.
/// </summary>
internal sealed class Parameter(
    Modifier? varargModifier,
    Token name,
    Token colon,
    Modifier? typeModifier,
    TypeSyntax type,
    Token? equalsToken,
    Expression? defaultValue) : SyntaxNode
{
    /// <summary>Gets the <c>vararg</c> before the name, or null.</summary>
    public Modifier? VarargModifier { get; } = varargModifier;
    public Token Name { get; } = name;
    public Token Colon { get; } = colon;

    /// <summary>Gets the <c>ref</c> or <c>mutating</c> before the type, or null.</summary>
    public Modifier? TypeModifier { get; } = typeModifier;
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

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitParameter(this);
}
