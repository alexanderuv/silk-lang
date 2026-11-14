using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Compiler.Syntax.Nodes.Statements;

/// <summary>
/// Represents a for loop statement (<c>for i in collection { ... }</c>,
/// <c>for i: Long in 1...n { ... }</c> or <c>for (key, value) in pairs { ... }</c>).
/// </summary>
internal sealed class ForStatement : Expression
{
    public ForStatement(
        Token? label,
        Token? atToken,
        Token forKeyword,
        Token? bindingKeyword,
        Token variableName,
        DestructuringPattern? destructuring,
        Token? colon,
        TypeSyntax? variableType,
        Token inKeyword,
        Expression iterable,
        Block body)
    {
        Label = label;
        AtToken = atToken;
        ForKeyword = forKeyword;
        BindingKeyword = bindingKeyword;
        Variable = variableName;
        Destructuring = destructuring;
        Colon = colon;
        VariableType = variableType;
        InKeyword = inKeyword;
        Iterable = iterable;
        Body = body;
    }

    public Token? Label { get; }
    public Token? AtToken { get; }
    public Token ForKeyword { get; }

    /// <summary>
    /// Gets the <c>let</c> or <c>var</c> written before the loop variable, if any. Loop
    /// variables take neither; the parser keeps it so the binder can say why.
    /// </summary>
    public Token? BindingKeyword { get; }

    /// <summary>
    /// Gets the loop variable's name. For a destructuring loop it is the first name
    /// of <see cref="Destructuring"/>.
    /// </summary>
    public Token Variable { get; }

    /// <summary>
    /// Gets the names the element is destructured into, or <see langword="null"/>
    /// for a single loop variable.
    /// </summary>
    public DestructuringPattern? Destructuring { get; }

    public Token? Colon { get; }
    public TypeSyntax? VariableType { get; }
    public Token InKeyword { get; }
    public Expression Iterable { get; }
    public Block Body { get; }

    public override TextSpan Span
    {
        get
        {
            var start = Label?.Span.Start ?? ForKeyword.Span.Start;
            return TextSpan.FromBounds(start, Body.Span.End);
        }
    }

    public override IEnumerable<SyntaxNode> Children
    {
        get
        {
            if (Destructuring != null)
                yield return Destructuring;
            if (VariableType != null)
                yield return VariableType;
            yield return Iterable;
            yield return Body;
        }
    }

    public override void Accept(SyntaxNodeVisitor visitor) => visitor.VisitForStatement(this);
    public override T Accept<T>(SyntaxNodeVisitor<T> visitor) => visitor.VisitForStatement(this);
}
