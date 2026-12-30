using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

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
    /// Gets whether an error can suggest a cast of <c>self</c>. In a constructor that depends on what is assigned before, so it does not
    /// count.
    /// </summary>
    public bool CanBeCast { get; init; }

    /// <summary>
    /// Gets whether this is a struct that the code around it can replace, so that no check of its properties holds.
    /// </summary>
    public bool CanBeReplaced { get; init; }

    /// <summary>
    /// Gets the base class whose member is used if this is written <c>super</c>, which is <c>Any</c> in a struct or an
    /// interface, or the interface in its angle brackets, and <see langword="null"/> for <c>self</c>. A call on <c>super</c>
    /// runs the method that it names and no override of it.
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
    /// Gets the accessor that runs where <c>super</c> names <paramref name="accessor"/>: that one, or the override of it that
    /// <see cref="InheritingType"/> has in an interface. The code names the overridden one if it cannot see that interface.
    /// </summary>
    /// <param name="accessor">The accessor, of the program or of .NET. Any other function is the one that runs.</param>
    public FunctionSymbol FindRunning(FunctionSymbol accessor) => InheritingType is { } type ? FindRunning(accessor, type) : accessor;

    /// <summary>
    /// Gets the accessor that runs for <paramref name="accessor"/> among those that <paramref name="type"/> has from its
    /// interfaces: that one, or the override of it in one of them.
    /// </summary>
    public static FunctionSymbol FindRunning(FunctionSymbol accessor, NamedTypeSymbol type)
    {
        if (accessor.ContainingType is not { IsInterface: true })
            return accessor;

        List<ValueMemberSymbol> overrides =
        [
            .. type.AllInterfaces
                .SelectMany(static inherited => inherited.InstanceMembers)
                .OfType<ValueMemberSymbol>()
                .Where(other => other.Implemented.Any(IsPropertyOfAccessor)),
        ];
        HashSet<ValueMemberSymbol> overridden = [.. overrides.SelectMany(static other => other.Implemented)];
        overrides.RemoveAll(overridden.Contains);

        // One with a body comes before one without. The binder has reported a use that several with a body are for.
        if ((overrides.Find(static other => !other.IsAbstract) ?? overrides.FirstOrDefault()) is not { } running)
            return accessor;
        return running.Implemented.First(IsPropertyOfAccessor).GetMethod == accessor ? running.GetMethod! : running.SetMethod ?? accessor;

        bool IsPropertyOfAccessor(ValueMemberSymbol property)
            => accessor is AccessorSymbol { Property: var declared } ? property == declared : property.GetMethod == accessor || property.SetMethod == accessor;
    }

    /// <summary>
    /// Gets whether this is only compared with another reference, in code that the program does not
    /// write (see <see cref="PropertyCopies"/>). It is then no use of the object, whose properties
    /// need not all be assigned.
    /// </summary>
    public bool IsOnlyCompared { get; init; }
}
