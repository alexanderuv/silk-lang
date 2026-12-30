using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// A <c>super</c>, <c>super&lt;S&gt;</c> for the base type <c>S</c>, or <c>super@T</c> for that of the type <c>T</c>
/// around it. The binder checks that a member follows.
/// </summary>
internal sealed class SuperExpression(
    Token superKeyword, Token? lessThan, TypeSyntax? baseType, Token? greaterThan, Token? atToken, Token? label) : Expression
{
    public Token SuperKeyword { get; } = superKeyword;
    public Token? LessThan { get; } = lessThan;
    public TypeSyntax? BaseType { get; } = baseType;
    public Token? GreaterThan { get; } = greaterThan;
    public Token? AtToken { get; } = atToken;
    public Token? Label { get; } = label;

    public override TextSpan Span => TextSpan.FromBounds(SuperKeyword.Span.Start, (Label ?? GreaterThan ?? SuperKeyword).Span.End);

    public override string Description => "'super' expression";
}
