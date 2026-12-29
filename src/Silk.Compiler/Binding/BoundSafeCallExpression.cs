using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// A safe call <c>a?.b</c> or <c>a?[i]</c>: <see cref="Access"/>, which uses a member or element of <see cref="Present"/>, if
/// <see cref="Receiver"/> has a value, and otherwise null, or nothing where
/// <see cref="Access"/> has no value, as where it is an assignment. The lowerer replaces it with a test for null.
/// </summary>
/// <param name="syntax">The syntax of the safe call, or of the assignment to it.</param>
/// <param name="receiver">
/// The value before the <c>?</c>, which may be null. If its type is not nullable, that is so only in a few cases, such as when
/// .NET code gives null against its annotations.
/// </param>
/// <param name="present">The local that holds the value of <paramref name="receiver"/> once it is known not to be null.</param>
/// <param name="access">The use of the member or element, or a block that assigns it.</param>
internal sealed class BoundSafeCallExpression(SyntaxNode syntax, BoundExpression receiver, VariableSymbol present, BoundExpression access) : BoundExpression
{
    /// <inheritdoc/>
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitSafeCallExpression(this);

    /// <summary>
    /// Gets the value before the <c>?</c>, which is evaluated once.
    /// </summary>
    public BoundExpression Receiver { get; } = receiver;

    /// <summary>
    /// Gets the local, of a type without <c>?</c>, that <see cref="Access"/> uses for the value of <see cref="Receiver"/>.
    /// </summary>
    public VariableSymbol Present { get; } = present;

    /// <summary>
    /// Gets the use of the member or element, which is evaluated, with its arguments, only if <see cref="Receiver"/> is not null.
    /// </summary>
    public BoundExpression Access { get; } = access;

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = access.Type.HasValue ? access.Type as NullableTypeSymbol ?? new NullableTypeSymbol(access.Type) : TypeSymbol.Unit;
}
