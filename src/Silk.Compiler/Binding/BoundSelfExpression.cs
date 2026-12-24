using System.Collections.Immutable;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// The object or struct that a method is called on: <c>self</c>, or what an unqualified member
/// belongs to. The method of a struct receives its address, so a member is used on the struct
/// itself, and any other use copies it.
/// </summary>
/// <param name="syntax">The <c>self</c>, or the name of the member.</param>
/// <param name="type">The type whose member the code is in.</param>
/// <param name="isMutable">Whether it is a struct that the code may change: in the body of a <c>mutating</c> member or in code that creates it.</param>
internal sealed class BoundSelfExpression(SyntaxNode syntax, DeclaredTypeSymbol type, bool isMutable) : BoundExpression, ILoweredNode
{
    public override SyntaxNode Syntax { get; } = syntax;

    /// <inheritdoc/>
    public override TResult Accept<TResult>(BoundTreeVisitor<TResult> visitor) => visitor.VisitSelfExpression(this);

    /// <inheritdoc/>
    void ILoweredNode.Accept(LoweredTreeVisitor visitor) => visitor.VisitSelfExpression(this);

    /// <inheritdoc/>
    public override TypeSymbol Type { get; } = type;

    /// <summary>
    /// Gets whether this is a place: a struct is in one, and an object is only a reference, which nothing assigns.
    /// </summary>
    public override bool IsPlace => Type.IsValueType;

    /// <inheritdoc/>
    public override bool IsMutablePlace { get; } = isMutable;

    /// <summary>
    /// Gets the base class whose member is used if this is written <c>super</c>, and <see langword="null"/> for
    /// <c>self</c>. A call on <c>super</c> runs the method that it names and no override of it (rule 5.5.9).
    /// </summary>
    public TypeSymbol? SuperType { get; init; }

    /// <summary>
    /// Gets the type of the program whose interfaces the members of <c>super</c> come from: that of the code, or for a
    /// <c>super</c> with a type in angle brackets that one. It is <see langword="null"/> for <c>self</c>, and where the
    /// type in the brackets is one of .NET.
    /// </summary>
    public DeclaredTypeSymbol? InheritingType => (SuperType, Syntax) switch
    {
        (null, _) => null,
        (_, SuperExpression { BaseType: null }) => (DeclaredTypeSymbol)Type,
        _ => SuperType as DeclaredTypeSymbol,
    };

    /// <summary>
    /// Gets the function that runs where <c>super</c> names <paramref name="function"/>: that one, or the override of it that
    /// <see cref="InheritingType"/> has in an interface. A call names the overridden one if the code cannot see that interface.
    /// </summary>
    public FunctionSymbol FindRunning(FunctionSymbol function)
    {
        if (function.EnclosingType is not InterfaceSymbol || InheritingType is not { } type)
            return function;

        if (function is MethodSymbol method)
            return FindRunning(method, type.AllInterfaces.SelectMany(static inherited => inherited.Methods), static other => other.Implemented);

        if (function is not AccessorSymbol { Property: var property })
            return function;

        var running = FindRunning(property, type.AllInterfaces.SelectMany(static inherited => inherited.Properties), static other => other.Implemented);
        return function == property.Getter ? running.Getter : running.Setter ?? function;
    }

    private static TMember FindRunning<TMember>(TMember named, IEnumerable<TMember> inherited, Func<TMember, ImmutableArray<TMember>> overriddenBy)
        where TMember : ValueSymbol
    {
        List<TMember> overrides = [.. inherited.Where(other => overriddenBy(other).Contains(named))];
        HashSet<TMember> overridden = [.. overrides.SelectMany(other => overriddenBy(other))];
        overrides.RemoveAll(overridden.Contains);

        // One with a body comes before one without (rule 5.5.9).
        return overrides.Find(static other => other is not (FunctionSymbol { IsAbstract: true } or PropertySymbol { IsAbstract: true })) ?? overrides.FirstOrDefault(named);
    }

    /// <summary>
    /// Gets whether this is only compared with another reference, in code that the program does not
    /// write (see <see cref="PropertyCopies"/>). It is then no use of the object, whose properties
    /// need not all be assigned.
    /// </summary>
    public bool IsOnlyCompared { get; init; }
}
