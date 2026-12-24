using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Expressions;

/// <summary>
/// Represents <c>super</c>, <c>super&lt;S&gt;</c>, which names the base type whose member is used, and
/// <c>super@T</c>, the <c>super</c> of the type <c>T</c> around it. A <c>.</c> and a member always follow it
/// (rule 5.5.9), which the binder checks.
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

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitSuperExpression(this);
}
