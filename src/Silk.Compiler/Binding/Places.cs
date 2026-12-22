using System.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Rebuilds the places that hold structs, and those that a call passes the address of (see
/// <see cref="BoundExpression.IsPlace"/>), so that one can be used more than once, or later than
/// where it is written. A struct that properties of other structs hold is in no place outside the
/// body of those structs: it is changed by changing a copy and storing that back (rule 4.4.2).
/// </summary>
internal static class Places
{
    /// <summary>
    /// Returns <paramref name="receiver"/> with whatever it evaluates stored in locals, whose
    /// declarations are added to <paramref name="declarations"/>: the object it is or whose field
    /// it is, or the array and the index whose element it is. A struct in a place stays there, and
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
    /// struct is one that may not be there, <paramref name="declarations"/> also read it, so that
    /// this fails before the arguments run, as it does when they are evaluated in place.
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
    /// Gets whether <paramref name="place"/> is a variable, a parameter, <c>self</c> or a field of a
    /// struct in one, whose address is the same whenever it is taken and takes no effect to get.
    /// </summary>
    public static bool IsFixed(BoundExpression place) => place switch
    {
        BoundVariableExpression or BoundParameterExpression or BoundSelfExpression => true,
        BoundFieldExpression { Receiver: { Type.IsValueType: true } outer } => IsFixed(outer),
        _ => false,
    };

    /// <summary>
    /// Gets whether <paramref name="value"/> is a struct read from a property of a struct through
    /// its getter, or a field of one, so that it is a copy that a change would be lost in unless
    /// it is stored back.
    /// </summary>
    public static bool IsCopyOfProperty(BoundExpression value) => value.Type.IsValueType && value switch
    {
        BoundCallExpression { Function: AccessorSymbol } => true,
        BoundFieldExpression { Receiver: { } receiver } => IsCopyOfProperty(receiver),
        _ => false,
    };

    /// <summary>
    /// Stores the place that <paramref name="copy"/> is read from, through one property or more, as
    /// <see cref="StoreReceiver"/> does. The properties are not read before <see cref="ReadCopies"/>
    /// takes the result, so what runs between the two may change them (rule 4.4.2.1).
    /// </summary>
    /// <param name="syntax">The syntax that the locals are needed for.</param>
    /// <param name="copy">A struct for which <see cref="IsCopyOfProperty"/> holds.</param>
    /// <param name="declarations">The statements that run first.</param>
    public static BoundExpression StoreOwner(SyntaxNode syntax, BoundExpression copy, List<BoundStatement> declarations) => copy switch
    {
        BoundCallExpression { Function: AccessorSymbol getter, Receiver: { } owner } read
            => new BoundCallExpression(read.Syntax, getter, [], receiver: StoreOwner(syntax, owner, declarations)),
        BoundFieldExpression { Receiver: { } owner } field when IsCopyOfProperty(owner)
            => new BoundFieldExpression(field.Syntax, field.Field, StoreOwner(syntax, owner, declarations)),
        _ => StoreReceiver(syntax, copy, declarations),
    };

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
    public static BoundExpression ReadCopies(SyntaxNode syntax, BoundExpression copy, List<BoundStatement> reads, List<BoundStatement> stores)
    {
        switch (copy)
        {
            case BoundCallExpression { Function: AccessorSymbol { Property.Setter: { } setter } getter, Receiver: { } receiver } read:
                var owner = ReadCopies(syntax, receiver, reads, stores);
                var variable = new VariableSymbol("<copy>", copy.Type, isMutable: true);
                reads.Add(new BoundVariableDeclaration(syntax, variable, new BoundCallExpression(read.Syntax, getter, [], receiver: owner)));
                var changed = new BoundVariableExpression(syntax, variable);
                stores.Insert(0, new BoundExpressionStatement(syntax, new BoundCallExpression(syntax, setter, [changed], receiver: Copy(owner))));
                return Copy(changed);
            case BoundFieldExpression { Receiver: { } receiver } field when IsCopyOfProperty(receiver):
                return new BoundFieldExpression(field.Syntax, field.Field, ReadCopies(syntax, receiver, reads, stores));
            default:
                return copy;
        }
    }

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
    /// <paramref name="declarations"/> a read of it if it may not be there.
    /// </summary>
    private static BoundExpression CheckPlace(SyntaxNode syntax, BoundExpression stored, List<BoundStatement> declarations)
    {
        if (MayBeMissing(stored))
            declarations.Add(new BoundExpressionStatement(syntax, Copy(stored)));
        return stored;

        static bool MayBeMissing(BoundExpression place) => place switch
        {
            BoundElementExpression => true,
            BoundFieldExpression { Receiver: { } outer } => !outer.Type.IsValueType || MayBeMissing(outer),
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
        BoundSelfExpression { Type: StructSymbol type } self => new BoundSelfExpression(self.Syntax, type, self.IsMutablePlace),
        BoundFieldExpression field => new BoundFieldExpression(field.Syntax, field.Field, field.Receiver is { } receiver ? Copy(receiver) : null),
        BoundElementExpression element => new BoundElementExpression(element.Syntax, Copy(element.Array), Copy(element.Index)),
        BoundLiteralExpression literal => new BoundLiteralExpression(literal.Syntax, literal.Value),
        BoundTypedConstantExpression constant => new BoundTypedConstantExpression(constant.Syntax, constant.Value, constant.Type),
        _ => throw new UnreachableException($"'{place.GetType().Name}' is not a place."),
    };
}
