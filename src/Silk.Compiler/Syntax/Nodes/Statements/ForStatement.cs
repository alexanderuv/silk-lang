using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

internal sealed class ForStatement(
    Token? label,
    Token? atToken,
    Token forKeyword,
    Token? bindingKeyword,
    Token? variableName,
    DestructuringPattern? destructuring,
    Token? colon,
    TypeSyntax? variableType,
    Token inKeyword,
    Expression iterable,
    Block body) : Statement
{
    public Token? Label { get; } = label;
    public Token? AtToken { get; } = atToken;
    public Token ForKeyword { get; } = forKeyword;

    /// <summary>
    /// Gets the <c>let</c> or <c>var</c> before the loop variable, which is an error that the binder explains.
    /// </summary>
    public Token? BindingKeyword { get; } = bindingKeyword;

    /// <summary>
    /// Gets the name of the loop variable, or <see langword="null"/> if there is a <see cref="Destructuring"/>.
    /// </summary>
    public Token? VariableName { get; } = (variableName is null) != (destructuring is null)
        ? variableName
        : throw new ArgumentException("A 'for' loop has either a variable name or a destructuring pattern.", nameof(variableName));

    /// <summary>
    /// Gets the names that the element is taken apart into, or <see langword="null"/> if there is a
    /// <see cref="VariableName"/>.
    /// </summary>
    public DestructuringPattern? Destructuring { get; } = destructuring;

    /// <summary>Gets <see cref="VariableName"/>, or the first name of <see cref="Destructuring"/>.</summary>
    public Token Variable => VariableName ?? Destructuring!.Names[0];

    public Token? Colon { get; } = colon;
    public TypeSyntax? VariableType { get; } = variableType;
    public Token InKeyword { get; } = inKeyword;
    public Expression Iterable { get; } = iterable;
    public Block Body { get; } = body;

    public override TextSpan Span
    {
        get
        {
            var start = Label?.Span.Start ?? ForKeyword.Span.Start;
            return TextSpan.FromBounds(start, Body.Span.End);
        }
    }

    public override string Description => "'for' loop";
}
