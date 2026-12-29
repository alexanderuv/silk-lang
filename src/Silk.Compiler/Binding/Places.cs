using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Rebuilds the places that hold structs, and those that a call passes the address of (see
/// <see cref="BoundExpression.IsPlace"/>), so that one can be used more than once, or later than
/// where it is written. A struct that a property holds is in no place: it is changed by changing a
/// copy and storing that back. The exception is the body of the struct with the property,
/// if that has no custom accessor.
/// </summary>
internal static class Places
{
    /// <summary>
    /// Returns <paramref name="receiver"/> with whatever it evaluates stored in locals, whose
    /// declarations are added to <paramref name="declarations"/>: the object it is or whose field
    /// it is, or the array and the index whose element it is. The <c>self</c> of a class is always the
    /// same object, and so is what the local of a safe call holds, so they need no local. A struct in a place stays there, and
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
        if (receiver is BoundSelfExpression or BoundVariableExpression { Variable.IsCopyOfNullable: true })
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
        BoundCastExpression { Kind: CastKind.InPlace } cast => new BoundCastExpression(cast.Syntax, StoreObject(syntax, cast.Operand, declarations), cast.Type, cast.Kind),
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
    /// backing field.
    /// </summary>
    /// <remarks>
    /// For such an array, <c>ldelema</c> throws <c>ArrayTypeMismatchException</c>. With the <c>readonly.</c> prefix it does not,
    /// which is what C# writes for an <c>in</c> argument, but IL verification does not accept that address as an argument.
    /// </remarks>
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
    /// Gets whether <paramref name="call"/> is one of a <c>mutating</c> method on a struct read from a property.
    /// </summary>
    public static bool ChangesCopyOfReceiver(BoundCallExpression call)
        => call is { Function.IsMutating: true, Receiver: { } receiver } && IsCopyOfProperty(receiver);

    /// <summary>
    /// Gets whether the argument at <paramref name="index"/> of <paramref name="call"/> passes a
    /// field of a struct read from a property by reference.
    /// </summary>
    public static bool PassesFieldOfCopy(BoundCallExpression call, int index)
        => call.ParameterOf(index).TakesVariable && IsFieldOfCopy(call.Arguments[index]);

    /// <summary>
    /// Finds the reads of the properties and indexers that a change of <paramref name="value"/>, a
    /// struct that may change, is stored back through, from the right. The path stops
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
                changed = read.Receiver is { } owner && SetterOf(read) is { } setter && ChangesOwner(setter, owner.Type) ? owner : null;
            }
            else
            {
                changed = (changed as BoundFieldExpression)?.Receiver;
            }
        }
    }

    /// <summary>
    /// Gets whether <paramref name="setter"/> changes the struct whose property it assigns, so that it can be used only on
    /// a struct that may change, and that struct is stored back too if it is a copy itself. A .NET setter does,
    /// unless it or the struct is <c>readonly</c>. The default setter of an interface never has that mark: one of a Silk
    /// interface changes no struct, because it is not <c>mutating</c>, and one of another counts as any .NET setter.
    /// </summary>
    /// <param name="setter">The setter, one of the struct or a default one of its interfaces.</param>
    /// <param name="type">The type of the struct.</param>
    public static bool ChangesOwner(FunctionSymbol setter, TypeSymbol type) => setter switch
    {
        MetadataMethod { DeclaringType: { IsInterface: true, Assembly.IsSilk: true } } => false,
        MetadataMethod method => !method.IsReadOnly && type is not (StructSymbol { IsReadOnly: true } or MetadataTypeSymbol { IsReadOnly: true }),
        _ => setter.IsMutating,
    };

    /// <summary>
    /// Gets the setter of the property that <paramref name="read"/> reads, or <see langword="null"/>
    /// if it reads none that can be assigned.
    /// </summary>
    public static FunctionSymbol? SetterOf(BoundCallExpression read)
        => read.Function is AccessorSymbol { Property: var property } ? property.Setter : read.Property?.Setter?.Method;

    /// <summary>
    /// Stores the place that <paramref name="copy"/> is read from, through one property or more, as
    /// <see cref="StoreReceiver"/> does. The path stops at the first object from the right, which is
    /// changed in place. The properties are not read before <see cref="PropertyCopies"/> takes the
    /// result, so what runs between the two may change them. A parameter and a <c>let</c> with an
    /// initializer always hold the same object, so they need no local, and two paths from one are
    /// known to start at the same object.
    /// </summary>
    /// <param name="syntax">The syntax that the locals are needed for.</param>
    /// <param name="copy">
    /// A struct for which <see cref="IsCopyOfProperty"/> holds, or a field, of any type, for which
    /// <see cref="IsFieldOfCopy"/> does.
    /// </param>
    /// <param name="declarations">The statements that run first.</param>
    public static BoundExpression StoreOwner(SyntaxNode syntax, BoundExpression copy, List<BoundStatement> declarations) => copy switch
    {
        BoundFieldExpression { Receiver: { } outer } field
            => new BoundFieldExpression(field.Syntax, field.Field, StoreOwner(syntax, outer, declarations)),
        BoundCallExpression read => Read(read, read.Receiver switch
        {
            null or BoundParameterExpression or BoundVariableExpression { Variable: { IsMutable: false, HasInitializer: true } } => read.Receiver,
            var owner when IsCopyOfProperty(owner) => StoreOwner(syntax, owner, declarations),
            // An object may be a field of a copy too. It is not part of that copy.
            var owner => StoreReceiver(syntax, owner, declarations),
        }),
        _ => throw new UnreachableException($"'{copy.GetType().Name}' is not part of a copy."),
    };

    /// <summary>
    /// Returns a read like <paramref name="property"/> of <paramref name="owner"/>, or of a static property.
    /// </summary>
    public static BoundCallExpression Read(BoundCallExpression property, BoundExpression? owner)
        => new(property.Syntax, property.Function, [], receiver: owner) { Property = property.Property };

    /// <summary>
    /// Returns what <paramref name="getter"/> is called on to read a property of
    /// <paramref name="copy"/>, a place in <see cref="PropertyCopies"/>: the place, or only its
    /// value if the getter does not say that it leaves the struct unchanged. Such a getter runs on a
    /// copy that is not stored back.
    /// </summary>
    public static BoundExpression ReceiverOfGetter(BoundExpression copy, FunctionSymbol getter)
        => getter is MetadataMethod { IsReadOnly: false } ? new BoundBlockExpression(copy.Syntax, [], copy) : copy;

    /// <summary>
    /// Gets whether two results of <see cref="StoreReceiver"/> or <see cref="StoreArgument"/> are the
    /// same place or value, whatever the locals in them hold.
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
        (BoundCastExpression { Kind: CastKind.InPlace } a, BoundCastExpression { Kind: CastKind.InPlace } b) => AreSame(a.Operand, b.Operand),
        _ => false,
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
    /// Gets how many of <paramref name="arguments"/> are stored in locals when nothing that they change may be read before
    /// they have run: a variable stays in place if no argument that could change it runs after it.
    /// </summary>
    public static int CountToStore(IReadOnlyList<BoundExpression> arguments)
    {
        var stored = arguments.Count;
        while (stored > 0 && arguments[stored - 1] is BoundLiteralExpression or BoundTypedConstantExpression or BoundVariableExpression or BoundParameterExpression)
            stored--;
        return stored;
    }

    /// <summary>
    /// Gets whether <paramref name="place"/> is a variable, a parameter or <c>self</c>, or a field of
    /// a struct in one, so that getting its address has no effect and always gives the same one.
    /// </summary>
    public static bool HasFixedAddress(BoundExpression place) => place switch
    {
        BoundVariableExpression or BoundParameterExpression or BoundSelfExpression => true,
        BoundFieldExpression { Receiver: { Type.IsValueType: true } outer } => HasFixedAddress(outer),
        _ => false,
    };

    /// <summary>
    /// Copies <paramref name="place"/>, a result of <see cref="StoreObject"/>, <see cref="StoreReference"/>
    /// or <see cref="StoreArgument"/>, or a place in <see cref="PropertyCopies"/>, so that a tree that uses it twice shares no node.
    /// </summary>
    public static BoundExpression Copy(BoundExpression place) => place switch
    {
        BoundVariableExpression variable => new BoundVariableExpression(variable.Syntax, variable.Variable),
        BoundParameterExpression parameter => new BoundParameterExpression(parameter.Syntax, parameter.Parameter),
        BoundSelfExpression { Type: DeclaredTypeSymbol type } self => new BoundSelfExpression(self.Syntax, type, self.IsMutablePlace) { SuperType = self.SuperType },
        BoundFieldExpression field => new BoundFieldExpression(field.Syntax, field.Field, field.Receiver is { } receiver ? Copy(receiver) : null),
        BoundElementExpression element => new BoundElementExpression(element.Syntax, Copy(element.Array), Copy(element.Index)),
        BoundCastExpression { Kind: CastKind.InPlace } cast => new BoundCastExpression(cast.Syntax, Copy(cast.Operand), cast.Type, cast.Kind),
        BoundLiteralExpression literal => new BoundLiteralExpression(literal.Syntax, literal.Value),
        BoundTypedConstantExpression constant => new BoundTypedConstantExpression(constant.Syntax, constant.Value, constant.Type),
        _ => throw new UnreachableException($"'{place.GetType().Name}' is not a place."),
    };
}
