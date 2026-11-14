using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound literal expression. <see cref="Value"/> has the CLR type of <see cref="Type"/>.
/// </summary>
internal sealed class BoundLiteralExpression : BoundExpression
{
    public BoundLiteralExpression(SyntaxNode syntax, object value, TypeSymbol type, bool adaptsToTargetType = false)
    {
        Syntax = syntax;
        Value = value;
        Type = type;
        AdaptsToTargetType = adaptsToTargetType;
    }

    public override SyntaxNode Syntax { get; }

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitLiteralExpression(this);

    /// <summary>
    /// Gets the literal value.
    /// </summary>
    public object Value { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type { get; }

    /// <summary>
    /// Gets whether this is an integer literal without a suffix (possibly negated),
    /// whose type adapts to the integer type expected by its context when the value
    /// fits, e.g. <c>let b: Byte = 255</c>.
    /// </summary>
    public bool AdaptsToTargetType { get; }
}
