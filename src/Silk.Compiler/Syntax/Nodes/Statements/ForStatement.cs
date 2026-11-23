using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a for loop statement (<c>for i in collection { ... }</c>,
/// <c>for i: Long in 1...n { ... }</c> or <c>for (key, value) in pairs { ... }</c>).
/// </summary>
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
    /// Gets the <c>let</c> or <c>var</c> written before the loop variable, if any. Loop
    /// variables take neither; the parser keeps it so the binder can say why.
    /// </summary>
    public Token? BindingKeyword { get; } = bindingKeyword;

    /// <summary>
    /// Gets the single loop variable's name, or <see langword="null"/> for a destructuring
    /// loop. Exactly one of <see cref="VariableName"/> and <see cref="Destructuring"/> is set.
    /// </summary>
    public Token? VariableName { get; } = (variableName is null) != (destructuring is null)
        ? variableName
        : throw new ArgumentException("A 'for' loop has either a variable name or a destructuring pattern.", nameof(variableName));

    /// <summary>
    /// Gets the names the element is destructured into, or <see langword="null"/>
    /// for a single loop variable.
    /// </summary>
    public DestructuringPattern? Destructuring { get; } = destructuring;

    /// <summary>
    /// Gets the loop variable's name: <see cref="VariableName"/>, or for a destructuring
    /// loop the first name of <see cref="Destructuring"/>, which holds it.
    /// </summary>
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

    public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.VisitForStatement(this);
}
