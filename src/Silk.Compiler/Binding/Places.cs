using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Rebuilds the places that hold structs, and those that a call passes the address of (see
/// <see cref="BoundExpression.IsPlace"/>), so that one can be used more than once, or later than
/// where it is written. A struct that a property holds is in no place, except in the body of the
/// struct with the property: it is changed by changing a copy and storing that back (rule 4.4.2).
/// </summary>
internal static class Places
{
    /// <summary>
    /// Returns <paramref name="receiver"/> with whatever it evaluates stored in locals, whose
    /// declarations are added to <paramref name="declarations"/>: the object it is or whose field
    /// it is, or the array and the index whose element it is. The <c>self</c> of a class is always the
    /// same object, so it needs no local. A struct in a place stays there, and
    /// one that is in none, such as the result of a call, is a copy that a local holds. The result
    /// can be evaluated any number of times (with <see cref="Copy"/>) after the declarations. It
    /// changes nothing, but it fails if there is no such element, or no object with the field.
    /// </summary>
    /// <param name="syntax">The syntax that the locals are needed for.</param>
    /// <param name="receiver">An object or a struct.</param>
    /// <param name="declarations">The declarations that run before the result is used.</param>
    public static BoundExpression StoreObject(SyntaxNode syntax, BoundExpression receiver, List<BoundStatement> declarations)
    {
        if (receiver is { IsPlace: true, Type.IsValueType: true })
            return StorePlace(syntax, receiver, declarations);
        if (receiver is BoundSelfExpression)
            return receiver;

        var variable = new VariableSymbol("<receiver>", receiver.Type);
        declarations.Add(new BoundVariableDeclaration(syntax, variable, receiver));
        return new BoundVariableExpression(syntax, variable);
    }

    /// <summary>
    /// Returns <paramref name="place"/>, whatever its type, with the object whose field it is, or
    /// the array and the index whose element it is, stored as <see cref="StoreObject"/> does.
    /// </summary>
    private static BoundExpression StorePlace(SyntaxNode syntax, BoundExpression place, List<BoundStatement> declarations) => place switch
    {
        BoundFieldExpression { Receiver: { } outer } field => new BoundFieldExpression(field.Syntax, field.Field, StoreObject(syntax, outer, declarations)),
        BoundElementExpression element => new BoundElementExpression(
            element.Syntax,
            StoreObject(syntax, element.Array, declarations),
            StoreArgument(syntax, element.Index, TypeSymbol.Int, declarations)),
        _ => place,
    };

    /// <summary>
    /// Stores <paramref name="receiver"/> as <see cref="StoreObject"/> does, for a call whose
    /// arguments run after the declarations and before the result is used. If the place of a
    /// struct is one that may not be there, or a static field, <paramref name="declarations"/> also
    /// read it, so that this fails, or runs the static constructor, before the arguments run, as
    /// it does when they are evaluated in place.
    /// </summary>
    /// <param name="syntax">The syntax that the locals are needed for.</param>
    /// <param name="receiver">An object or a struct.</param>
    /// <param name="declarations">The statements that run before the arguments.</param>
    public static BoundExpression StoreReceiver(SyntaxNode syntax, BoundExpression receiver, List<BoundStatement> declarations)
        => CheckPlace(syntax, StoreObject(syntax, receiver, declarations), declarations);

    /// <summary>
    /// Gets whether a call can pass the address of <paramref name="argument"/>. An array of
    /// objects may be one of a more derived type, and .NET gives no address of its elements that
    /// a method could write to. A property is no variable, also where it is used through its
    /// backing field (rule 4.4.2.2).
    /// </summary>
    public static bool HasAddress(BoundExpression argument)
        => argument.IsPlace && argument is not (BoundElementExpression { Type.IsValueType: false } or BoundFieldExpression { Field: BackingFieldSymbol });

    /// <summary>
    /// Gets whether <paramref name="value"/> is a struct read from a property through its getter, or
    /// a field of one, so that it is a copy that a change would be lost in unless it is stored back.
    /// </summary>
    public static bool IsCopyOfProperty(BoundExpression value) => value.Type.IsValueType && value switch
    {
        BoundCallExpression { Function: AccessorSymbol } or BoundCallExpression { Property.IsIndexer: false } => true,
        BoundFieldExpression { Receiver: { } receiver } => IsCopyOfProperty(receiver),
        _ => false,
    };

    /// <summary>
    /// Gets whether <paramref name="argument"/>, whose address a call passes, is a field of a copy
    /// for which <see cref="IsCopyOfProperty"/> holds.
    /// </summary>
    public static bool IsFieldOfCopy(BoundExpression argument) => argument is BoundFieldExpression { Receiver: { } receiver } && IsCopyOfProperty(receiver);

    /// <summary>
    /// Finds the reads of the properties and indexers that a change of <paramref name="value"/>, a
    /// struct that may change, is stored back through, from the right (rule 4.4.2). The path stops
    /// at an object, at a place, and at a struct that the setter of its property does not change.
    /// </summary>
    public static IEnumerable<BoundCallExpression> FindPropertiesToStore(BoundExpression value)
    {
        BoundExpression? changed = value;
        while (changed is { Type.IsValueType: true })
        {
            if (changed is BoundCallExpression read && (read.Function is AccessorSymbol || read.Property is not null))
            {
                yield return read;
                changed = SetterOf(read) is { } setter && ChangesOwner(setter) ? read.Receiver : null;
            }
            else
            {
                changed = (changed as BoundFieldExpression)?.Receiver;
            }
        }
    }

    /// <summary>
    /// Gets whether storing a copy back through <paramref name="setter"/> changes the struct whose
    /// property it assigns, so that this one is stored back too if it is a copy itself (rule 4.4).
    /// </summary>
    private static bool ChangesOwner(FunctionSymbol setter) => setter is MetadataMethod method ? !method.IsReadOnly : setter.IsMutating;

    /// <summary>
    /// Gets the setter of the property that <paramref name="read"/> reads, or <see langword="null"/>
    /// if it reads none that can be assigned.
    /// </summary>
    private static FunctionSymbol? SetterOf(BoundCallExpression read)
        => read.Function is AccessorSymbol { Property: var property } ? property.Setter : read.Property?.Setter?.Method;

    /// <summary>
    /// Stores the place that <paramref name="copy"/> is read from, through one property or more, as
    /// <see cref="StoreReceiver"/> does. The path stops at the first object from the right, which is
    /// changed in place, or at a struct that the setter of its property does not change. The
    /// properties are not read before <see cref="ReadCopies"/> takes the result, so what runs
    /// between the two may change them (rule 4.4.2.1). A parameter and a <c>let</c> with an
    /// initializer always hold the same object, so they need no local, and two paths from one are
    /// known to start at the same object.
    /// </summary>
    /// <param name="syntax">The syntax that the locals are needed for.</param>
    /// <param name="copy">A struct for which <see cref="IsCopyOfProperty"/> holds.</param>
    /// <param name="declarations">The statements that run first.</param>
    public static BoundExpression StoreOwner(SyntaxNode syntax, BoundExpression copy, List<BoundStatement> declarations) => copy switch
    {
        BoundCallExpression { Receiver: var owner } read when IsCopyOfProperty(read)
            => Read(read, owner is null ? null
                : SetterOf(read) is { } setter && ChangesOwner(setter) ? StoreOwner(syntax, owner, declarations)
                : StoreReceiver(syntax, owner, declarations)),
        BoundFieldExpression { Receiver: { } owner } field when IsCopyOfProperty(owner)
            => new BoundFieldExpression(field.Syntax, field.Field, StoreOwner(syntax, owner, declarations)),
        BoundParameterExpression or BoundVariableExpression { Variable: { IsMutable: false, HasInitializer: true } } => copy,
        _ => StoreReceiver(syntax, copy, declarations),
    };

    private static BoundCallExpression Read(BoundCallExpression property, BoundExpression? owner)
        => new(property.Syntax, property.Function, [], receiver: owner) { Property = property.Property };

    /// <summary>
    /// Reads the struct that each property on the way to <paramref name="copy"/> holds into a local,
    /// from the left, and returns the place in the last one where <paramref name="copy"/> may change.
    /// </summary>
    /// <param name="syntax">The syntax that the locals are needed for.</param>
    /// <param name="copy">A result of <see cref="StoreOwner"/>, every property of which has a setter.</param>
    /// <param name="reads">The declarations of the locals, which run before the change.</param>
    /// <param name="stores">
    /// The calls of the setters that store the locals back, which run after the change, in reverse order.
    /// </param>
    /// <param name="read">
    /// The properties that <paramref name="reads"/> read already, each with its local, which is used
    /// again: two changes of one struct would otherwise overwrite each other.
    /// </param>
    public static BoundExpression ReadCopies(
        SyntaxNode syntax,
        BoundExpression copy,
        List<BoundStatement> reads,
        List<BoundStatement> stores,
        List<(BoundExpression Property, VariableSymbol Copy)>? read = null)
    {
        switch (copy)
        {
            case BoundCallExpression { Receiver: var receiver } property when IsCopyOfProperty(property):
                if (read?.Find(known => AreSame(known.Property, property)).Copy is { } known)
                    return new BoundVariableExpression(syntax, known);

                var setter = SetterOf(property) ?? throw new UnreachableException($"The property of '{property.Function.Name}' has no setter.");
                var owner = receiver is null ? null : ReadCopies(syntax, receiver, reads, stores, read);
                var variable = new VariableSymbol("<copy>", property.Type, isMutable: true);
                var readFrom = receiver is not null && owner is not null && IsCopyOfProperty(receiver) ? ReceiverOfGetter(owner, property.Function) : owner;
                reads.Add(new BoundVariableDeclaration(syntax, variable, Read(property, readFrom)));
                read?.Add((property, variable));
                stores.Insert(0, new BoundExpressionStatement(syntax, new BoundCallExpression(
                    property.Syntax, setter, [new BoundVariableExpression(syntax, variable)], receiver: owner is null ? null : Copy(owner))));
                return new BoundVariableExpression(syntax, variable);
            case BoundFieldExpression { Receiver: { } outer } field when IsCopyOfProperty(outer):
                return new BoundFieldExpression(field.Syntax, field.Field, ReadCopies(syntax, outer, reads, stores, read));
            default:
                return Copy(copy);
        }
    }

    /// <summary>
    /// Returns what <paramref name="getter"/> is called on to read a property of
    /// <paramref name="copy"/>, a place in a result of <see cref="ReadCopies"/>: the place, or only its
    /// value if the getter does not say that it leaves the struct unchanged. Such a getter runs on a
    /// copy that is not stored back (rule 4.4.3).
    /// </summary>
    public static BoundExpression ReceiverOfGetter(BoundExpression copy, FunctionSymbol getter)
        => getter is MetadataMethod { IsReadOnly: false } ? new BoundBlockExpression(copy.Syntax, [], copy) : copy;

    /// <summary>
    /// Gets whether two results of <see cref="StoreOwner"/> or <see cref="StoreReceiver"/> are the
    /// same place, or the same property of one, whatever the locals in them hold.
    /// </summary>
    public static bool AreSame(BoundExpression? left, BoundExpression? right) => (left, right) switch
    {
        (null, null) => true,
        (BoundVariableExpression a, BoundVariableExpression b) => a.Variable == b.Variable,
        (BoundParameterExpression a, BoundParameterExpression b) => a.Parameter == b.Parameter,
        (BoundSelfExpression, BoundSelfExpression) => true,
        (BoundLiteralExpression a, BoundLiteralExpression b) => a.Value.Equals(b.Value),
        (BoundFieldExpression a, BoundFieldExpression b) => a.Field == b.Field && AreSame(a.Receiver, b.Receiver),
        (BoundElementExpression a, BoundElementExpression b) => AreSame(a.Array, b.Array) && AreSame(a.Index, b.Index),
        (BoundCallExpression a, BoundCallExpression b) => a.Function == b.Function && AreSame(a.Receiver, b.Receiver),
        _ => false,
    };

    /// <summary>
    /// Finds out whether two results of <see cref="StoreOwner"/> with different locals, each a field
    /// of a copy, can be in one struct when the program runs: both paths start with the same property,
    /// and the locals can hold one object, or an array and an index of one element.
    /// </summary>
    /// <param name="syntax">The syntax that the comparison is needed for.</param>
    /// <param name="left">The first field.</param>
    /// <param name="right">The second field.</param>
    /// <param name="core">The .NET types that the compiler needs.</param>
    /// <returns>
    /// The condition under which they are, or <see langword="null"/> if they never are or always are,
    /// which <see cref="AreSame"/> tells.
    /// </returns>
    public static BoundExpression? CompareOwners(SyntaxNode syntax, BoundExpression left, BoundExpression right, CoreTypes core)
    {
        var (first, second) = (FirstProperty(left), FirstProperty(right));
        return first.Function == second.Function && first.Receiver is { } a && second.Receiver is { } b && !AreSame(a, b) ? Compare(a, b) : null;

        BoundExpression? Compare(BoundExpression a, BoundExpression b) => (a, b) switch
        {
            (BoundFieldExpression { Receiver: { } x } f, BoundFieldExpression { Receiver: { } y } g) when f.Field == g.Field => Compare(x, y),
            (BoundElementExpression x, BoundElementExpression y) when AreSame(x.Array, y.Array) => CompareIndexes(x.Index, y.Index),
            (BoundElementExpression x, BoundElementExpression y) when AreSame(x.Index, y.Index) => Compare(x.Array, y.Array),
            (BoundElementExpression x, BoundElementExpression y) => And(Compare(x.Array, y.Array), CompareIndexes(x.Index, y.Index)),
            ({ Type.IsValueType: false }, { Type.IsValueType: false }) => OperatorTable.ApplyEquality(syntax, BinaryOperatorKind.ReferenceEquals, Copy(a), Copy(b), core),
            _ => null,
        };

        // Two constants that are not the same never are.
        BoundExpression? CompareIndexes(BoundExpression a, BoundExpression b)
            => (a, b) is (BoundLiteralExpression, BoundLiteralExpression) ? null : Apply(BinaryOperatorKind.Equals, Copy(a), Copy(b));

        BoundExpression? And(BoundExpression? a, BoundExpression? b)
            => a is null || b is null ? null : Apply(BinaryOperatorKind.And, a, b);

        BoundExpression? Apply(BinaryOperatorKind kind, BoundExpression a, BoundExpression b) => OperatorTable.ApplyBinary(syntax, kind, a, b).Expression;
    }

    /// <summary>
    /// Returns <paramref name="field"/>, a result of <see cref="StoreOwner"/>, with the owner of its
    /// first property replaced by that of <paramref name="other"/>, which is the same one.
    /// </summary>
    public static BoundExpression WithOwnerOf(BoundExpression field, BoundExpression other)
    {
        var owner = FirstProperty(other).Receiver;
        return Replace(field);

        BoundExpression Replace(BoundExpression path) => path switch
        {
            BoundFieldExpression { Receiver: { } outer } inner => new BoundFieldExpression(inner.Syntax, inner.Field, Replace(outer)),
            BoundCallExpression { Receiver: { } outer } read when IsCopyOfProperty(outer) => Read(read, Replace(outer)),
            BoundCallExpression read => Read(read, owner),
            _ => throw new UnreachableException($"'{path.GetType().Name}' is not part of a copy."),
        };
    }

    /// <summary>
    /// Gets the first property from the left on the way to <paramref name="copy"/>, a result of <see cref="StoreOwner"/>.
    /// </summary>
    private static BoundCallExpression FirstProperty(BoundExpression copy) => copy switch
    {
        BoundFieldExpression { Receiver: { } outer } => FirstProperty(outer),
        BoundCallExpression { Receiver: { } outer } when IsCopyOfProperty(outer) => FirstProperty(outer),
        BoundCallExpression read => read,
        _ => throw new UnreachableException($"'{copy.GetType().Name}' is not part of a copy."),
    };

    /// <summary>
    /// Stores <paramref name="variable"/>, a place whose address a call passes, as
    /// <see cref="StoreReceiver"/> does for a call whose other arguments run after the
    /// declarations. The result is the same place, not a copy of its value.
    /// </summary>
    /// <param name="syntax">The syntax that the locals are needed for.</param>
    /// <param name="variable">The place, whatever its type.</param>
    /// <param name="declarations">The statements that run before the arguments.</param>
    public static BoundExpression StoreReference(SyntaxNode syntax, BoundExpression variable, List<BoundStatement> declarations)
        => CheckPlace(syntax, StorePlace(syntax, variable, declarations), declarations);

    /// <summary>
    /// Returns <paramref name="stored"/>, a stored place, after adding to
    /// <paramref name="declarations"/> a read of it if finding it may fail or run a static constructor.
    /// </summary>
    private static BoundExpression CheckPlace(SyntaxNode syntax, BoundExpression stored, List<BoundStatement> declarations)
    {
        if (HasEffect(stored))
            declarations.Add(new BoundExpressionStatement(syntax, Copy(stored)));
        return stored;

        static bool HasEffect(BoundExpression place) => place switch
        {
            BoundElementExpression => true,
            BoundFieldExpression { Receiver: var outer } => outer is not { Type.IsValueType: true } || HasEffect(outer),
            _ => false,
        };
    }

    /// <summary>
    /// Returns <paramref name="argument"/>, or, if it is not a constant, a local that holds its
    /// value, whose declaration is added to <paramref name="declarations"/>. The result can be
    /// evaluated any number of times (with <see cref="Copy"/>) after the declaration.
    /// </summary>
    /// <param name="syntax">The syntax that the local is needed for.</param>
    /// <param name="argument">The index of an array element, or an argument of an indexer.</param>
    /// <param name="type">The type of the parameter, which an argument of type <c>Nothing</c> lacks.</param>
    /// <param name="declarations">The declarations that run before the result is used.</param>
    public static BoundExpression StoreArgument(SyntaxNode syntax, BoundExpression argument, TypeSymbol type, List<BoundStatement> declarations)
    {
        if (argument is BoundLiteralExpression or BoundTypedConstantExpression)
            return argument;

        var variable = new VariableSymbol("<argument>", type);
        declarations.Add(new BoundVariableDeclaration(syntax, variable, argument));
        return new BoundVariableExpression(syntax, variable);
    }

    /// <summary>
    /// Copies <paramref name="place"/>, a result of <see cref="StoreObject"/>, <see cref="ReadCopies"/>,
    /// <see cref="StoreReference"/> or <see cref="StoreArgument"/>, so that a tree that uses it twice shares no node.
    /// </summary>
    public static BoundExpression Copy(BoundExpression place) => place switch
    {
        BoundVariableExpression variable => new BoundVariableExpression(variable.Syntax, variable.Variable),
        BoundParameterExpression parameter => new BoundParameterExpression(parameter.Syntax, parameter.Parameter),
        BoundSelfExpression { Type: DeclaredTypeSymbol type } self => new BoundSelfExpression(self.Syntax, type, self.IsMutablePlace),
        BoundFieldExpression field => new BoundFieldExpression(field.Syntax, field.Field, field.Receiver is { } receiver ? Copy(receiver) : null),
        BoundElementExpression element => new BoundElementExpression(element.Syntax, Copy(element.Array), Copy(element.Index)),
        BoundLiteralExpression literal => new BoundLiteralExpression(literal.Syntax, literal.Value),
        BoundTypedConstantExpression constant => new BoundTypedConstantExpression(constant.Syntax, constant.Value, constant.Type),
        _ => throw new UnreachableException($"'{place.GetType().Name}' is not a place."),
    };
}
