using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Members of a value of a reference type that a test has narrowed to a struct. What the value could do before the test, it does
/// with the same effect after it, so a member that it had already runs on the object and not on a copy (rule 7.12.2).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets what <paramref name="member"/>, one that <paramref name="receiver"/> has, runs on. That is the object if the receiver is a
    /// smart-cast value of a struct that has the member through one of its other types too: the struct in it (see
    /// <see cref="CastKind.InPlace"/>). A member that the struct only inherits, such as a default of an interface, always runs on an
    /// object, so it runs on this one, as one of the type that declares it. Otherwise it is the receiver itself.
    /// </summary>
    private BoundExpression OnObject(ValueSymbol member, BoundExpression receiver)
    {
        if (receiver is not { Syntax: { } syntax, Type: NamedTypeSymbol { IsValueType: true } type } || !IsOfObject(member, type, receiver))
            return receiver;

        return member.ContainingType is { IsValueType: false } declaring
            ? new BoundConversionExpression(receiver, (declaring as MetadataTypeSymbol)?.SilkType ?? declaring, syntax)
            : InPlace(receiver, type);
    }

    /// <summary>
    /// Gets what the setter of <paramref name="property"/>, or of an indexer, runs on, and the getter too if the property
    /// <paramref name="isRead"/> before. <paramref name="receiver"/> is what the property is used on, or the result of
    /// <see cref="OnObject"/> for it: the other types may have only the getter, or only the setter.
    /// </summary>
    [return: NotNullIfNotNull(nameof(receiver))]
    private BoundExpression? OnObjectToSet(ValueSymbol property, BoundExpression? receiver, bool isRead)
    {
        var value = receiver is BoundCastExpression { Kind: CastKind.InPlace, Operand: BoundConversionExpression { Operand: var copied } } ? copied : receiver;
        return value is { Type: NamedTypeSymbol { IsValueType: true } type } && IsOfObject(property, type, value, isRead, isAssigned: true) ? InPlace(value, type) : value;
    }

    private static BoundCastExpression InPlace(BoundExpression value, NamedTypeSymbol type)
        => new(value.Syntax!, new BoundConversionExpression(value, TypeSymbol.Any, value.Syntax!), type, CastKind.InPlace);

    /// <summary>
    /// Gets whether <paramref name="value"/>, one of the struct <paramref name="type"/>, comes from an object that has
    /// <paramref name="member"/> of the struct through another type of the value too: the member implements or overrides one of that type.
    /// So does one that the struct inherits. Of a property, that is asked of the getter if it <paramref name="isRead"/>, and of the
    /// setter if it <paramref name="isAssigned"/>.
    /// </summary>
    private bool IsOfObject(ValueSymbol member, NamedTypeSymbol type, BoundExpression value, bool isRead = true, bool isAssigned = false)
    {
        var types = TypesOfObject(value);
        if (types.IsEmpty)
            return false;
        if (member.ContainingType is { IsValueType: false })
            return true;

        // A method of a .NET struct can hide one of these instead. It then has a slot of its own if it implements one of an interface, and none otherwise.
        if (member is FunctionSymbol method and not (MetadataMethod { IsVirtual: false } or MetadataMethod { IsNewSlot: true })
            && _core.MethodsOfAny.Any(ofAny => ofAny.Name == method.Name && HaveSameParameters(ofAny, method)))
        {
            return true;
        }

        if (type is MetadataTypeSymbol { Assembly.IsSilk: false } dotNet)
        {
            ImmutableArray<MetadataMethod> slots = [.. SlotsLike(member, types)];
            return UsedOf(member).All(own => own is MetadataMethod used && slots.Any(slot => dotNet.Runs(used, slot)));
        }

        return ImplementedIn(type, member).Any(implemented
            => implemented.ContainingType is { } declaring && types.Any(other => DerivesFrom(other, declaring)) && UsedOf(implemented).All(static used => used is not null));

        IEnumerable<FunctionSymbol?> UsedOf(ValueSymbol used)
        {
            if (PropertyOf(used) is not ValueMemberSymbol property)
                return [(FunctionSymbol)used];

            return new[] { (IsUsed: isRead, Accessor: property.GetMethod), (IsUsed: isAssigned, Accessor: property.SetMethod) }
                .Where(static accessor => accessor.IsUsed).Select(static accessor => accessor.Accessor);
        }
    }

    /// <summary>
    /// Gets the methods and accessors of members with the name of <paramref name="member"/> that the interfaces among
    /// <paramref name="types"/>, and those that they extend, have.
    /// </summary>
    private IEnumerable<MetadataMethod> SlotsLike(ValueSymbol member, ImmutableArray<TypeSymbol> types)
        => types.OfType<NamedTypeSymbol>()
            .Where(static other => other.IsInterface)
            .SelectMany(static other => other.AllInterfaces.Prepend(other))
            .SelectMany(static @interface => PublicMembersOf(@interface).Concat(IndexersOf(@interface)))
            .Where(declared => declared.Name == member.Name)
            .SelectMany(static declared => InterfaceMembers.SlotsOf(PropertyOf(declared)));

    /// <summary>
    /// Gets the property that <paramref name="member"/> is if it is a .NET indexer, or the member itself.
    /// </summary>
    private static ValueSymbol PropertyOf(ValueSymbol member) => member is MetadataIndexer { Property: var property } ? property : member;

    /// <summary>
    /// Gets the reference types that <paramref name="value"/>, one of a struct, has because it comes from an object, or nothing if it comes
    /// from none: the declared type of a smart-cast value and those that are proved for it. Where the value is one of several, as that
    /// of a conditional, they are the types that all of them have. One that is no object is then boxed, as it is without the test.
    /// <see cref="Lowering.SmartCastObjects.Find"/> finds the object of the same values.
    /// </summary>
    private ImmutableArray<TypeSymbol> TypesOfObject(BoundExpression value)
    {
        if (!value.Type.IsValueType || value.Syntax is AsExpression)
            return [];

        return value switch
        {
            BoundCastExpression { Kind: CastKind.Known, Operand: var operand, OtherTypes: var others }
                => operand.Type.IsValueType ? TypesOfObject(operand) : [operand.Type.NonNullable, .. others.Where(static type => !type.IsValueType)],
            BoundVariableExpression { Variable: var present } when _nullableReceivers.TryGetValue(present, out var receiver) => TypesOfObject(receiver),
            BoundNotNullExpression { Operand: var operand } => TypesOfObject(operand),
            BoundConversionExpression { Operand: var operand, Type: NullableTypeSymbol { UnderlyingType: var underlying } } when operand.Type == underlying => TypesOfObject(operand),
            BoundNullCoalescingExpression { Left: var left, Right: var right } => TypesOfAll([left, right]),
            BoundIfExpression { Then: var then, Else: { } @else } => TypesOfAll([then, @else]),
            BoundWhenExpression { Entries: var entries, Else: var @else } => TypesOfAll([.. entries.Select(static entry => entry.Body), .. @else is null ? (BoundExpression[])[] : [@else]]),
            BoundTryExpression { Body: var body, Catches: var catches } => TypesOfAll([body, .. catches.Select(static clause => clause.Body)]),
            BoundBlockExpression { Value: { } last } => TypesOfObject(last),
            _ => [],
        };
    }

    /// <summary>
    /// Gets the <see cref="TypesOfObject"/> that all of <paramref name="values"/> have which come from an object, which are at least
    /// <c>Any</c>. A struct that comes from none has all types that are proved for another one.
    /// </summary>
    private ImmutableArray<TypeSymbol> TypesOfAll(ReadOnlySpan<BoundExpression> values)
    {
        List<ImmutableArray<TypeSymbol>> all = [];
        foreach (var value in values)
        {
            if (TypesOfObject(value) is { IsEmpty: false } types)
                all.Add(types);
        }

        return all is [] ? [] : [.. all.SelectMany(static types => types).Append(TypeSymbol.Any).Distinct().Where(type => all.TrueForAll(types => types.Any(other => DerivesFrom(other, type))))];
    }
}
