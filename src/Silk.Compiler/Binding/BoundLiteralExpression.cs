using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Represents a bound literal expression (string or integer).
/// </summary>
public sealed class BoundLiteralExpression : BoundExpression
{
    public BoundLiteralExpression(SyntaxNode syntax, object value, TypeSymbol type)
    {
        Syntax = syntax;
        Value = value;
        Type = type;
    }

    public override SyntaxNode? Syntax { get; }

    /// <summary>
    /// Gets the literal value.
    /// </summary>
    public object Value { get; }

    /// <inheritdoc/>
    public override TypeSymbol Type { get; }
}
