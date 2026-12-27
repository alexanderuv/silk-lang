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
            : new BoundCastExpression(syntax, new BoundConversionExpression(receiver, TypeSymbol.Any, syntax), type, CastKind.InPlace);
    }

    /// <summary>
    /// Gets what the setter of <paramref name="property"/>, or of an indexer, runs on, where <paramref name="receiver"/> is what the property
    /// is used on (see <see cref="OnObject"/>): the other types may have only the getter, and the setter is then one of the struct alone.
    /// </summary>
    [return: NotNullIfNotNull(nameof(receiver))]
    private BoundExpression? OnObjectToSet(ValueSymbol property, BoundExpression? receiver)
        => receiver is BoundCastExpression { Kind: CastKind.InPlace, Operand: BoundConversionExpression { Operand: var value }, Type: NamedTypeSymbol type }
            && !IsOfObject(property, type, value, isAssigned: true)
                ? value
                : receiver;

    /// <summary>
    /// Gets whether <paramref name="value"/>, one of the struct <paramref name="type"/>, comes from an object that has
    /// <paramref name="member"/> of the struct through another type of the value too: the member implements or overrides one of that type.
    /// So does one that the struct inherits. A property that <paramref name="isAssigned"/> counts only if it has a setter there.
    /// </summary>
    private bool IsOfObject(ValueSymbol member, NamedTypeSymbol type, BoundExpression value, bool isAssigned = false)
    {
        var types = TypesOfObject(value);
        if (types.IsEmpty)
            return false;

        return member.ContainingType is { IsValueType: false }
            || member is FunctionSymbol method && _core.MethodsOfAny.Any(ofAny => ofAny.Name == method.Name && HaveSameParameters(ofAny, method))
            || (type is MetadataTypeSymbol { Assembly.IsSilk: false } dotNet ? ImplementedInDotNet(dotNet, member, types) : ImplementedIn(type, member).Where(IsOfOtherType)).Any(IsUsed);

        bool IsUsed(ValueSymbol implemented)
            => !(isAssigned && implemented is ValueMemberSymbol { HasSetter: false } or MetadataIndexer { Property.HasSetter: false });

        bool IsOfOtherType(ValueSymbol implemented)
            => implemented.ContainingType is { } declaring && types.Any(other => DerivesFrom(other, declaring));
    }

    /// <summary>
    /// Gets the members of the interfaces among <paramref name="types"/>, and of those that they extend, that <paramref name="member"/>
    /// implements, a public one of the struct <paramref name="type"/>, which is not from Silk. .NET finds it by its name and signature,
    /// unless the struct names another method for the interface.
    /// </summary>
    private IEnumerable<ValueSymbol> ImplementedInDotNet(MetadataTypeSymbol type, ValueSymbol member, ImmutableArray<TypeSymbol> types)
        => types.OfType<NamedTypeSymbol>()
            .Where(static other => other.IsInterface)
            .SelectMany(static other => other.AllInterfaces.Prepend(other))
            .SelectMany(static @interface => PublicMembersOf(@interface).Concat(IndexersOf(@interface)))
            .Where(declared => declared.Name == member.Name && AreSameMember(declared, member))
            .Where(declared => InterfaceMembers.SlotsOf(PropertyOf(declared)).All(slot => type.FindBodyOf(slot) is not { } body || MethodsOf(PropertyOf(member)).Contains(body)));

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
            BoundBlockExpression { Value: { } last } => TypesOfObject(last),
            _ => [],
        };
    }

    /// <summary>
    /// Gets the <see cref="TypesOfObject"/> that all of <paramref name="values"/> have which come from an object. A struct that comes from
    /// none has all types that are proved for another one.
    /// </summary>
    private ImmutableArray<TypeSymbol> TypesOfAll(ReadOnlySpan<BoundExpression> values)
    {
        List<ImmutableArray<TypeSymbol>> all = [];
        foreach (var value in values)
        {
            if (TypesOfObject(value) is { IsEmpty: false } types)
                all.Add(types);
        }

        return [.. all.SelectMany(static types => types).Distinct().Where(type => all.TrueForAll(types => types.Any(other => DerivesFrom(other, type))))];
    }
}
