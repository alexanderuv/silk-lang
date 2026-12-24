using System.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Copies of the structs that properties hold, which one change is made in: <see cref="Reads"/>
/// makes them, the code between uses <see cref="Targets"/>, and <see cref="Stores"/> stores them back
/// through the setters (rule 4.4.2).
/// </summary>
/// <remarks>
/// <para>
/// A call can change several fields, each on a path of its own: <c>F(&amp;a.S.X, &amp;b.S.Y)</c>. Paths
/// that start with the same property of one owner, an object or a place, share their copies. With two
/// copies, the one that is stored back last would overwrite the change of the other.
/// </para>
/// <para>
/// Every owner has a number, that of the first path that starts at it. If the compiler knows all of
/// them, each copy is a local. Whether <c>a</c> and <c>b</c> are one object may be known only when the
/// program runs, though. The numbers are then computed before the reads, the copies are elements of
/// arrays, at the number of their owner, and a path reads and stores only what no path before it does.
/// </para>
/// </remarks>
internal sealed class PropertyCopies
{
    private readonly SyntaxNode _syntax;

    // The number of the owner of each path: a constant or a local.
    private readonly List<BoundExpression> _owners = [];

    // The properties that are read, by their paths from the owner.
    private readonly List<Step> _steps = [];

    private readonly List<BoundStatement> _reads = [];
    private readonly List<BoundStatement> _stores = [];

    /// <summary>
    /// Copies the structs that the properties on <paramref name="paths"/> hold.
    /// </summary>
    /// <param name="syntax">The syntax that the copies are needed for.</param>
    /// <param name="paths">
    /// Results of <see cref="Places.StoreOwner"/> that are in a copy, every property of which
    /// that a copy is stored back through has a setter.
    /// </param>
    public PropertyCopies(SyntaxNode syntax, params IReadOnlyList<BoundExpression> paths)
    {
        _syntax = syntax;
        for (var i = 0; i < paths.Count; i++)
            _owners.Add(NumberOwner(paths, i));

        var targets = new BoundExpression[paths.Count];
        for (var i = 0; i < targets.Length; i++)
            targets[i] = Copy(paths[i], i, isStored: true);
        Targets = targets;
    }

    /// <summary>
    /// Gets the statements that read the properties, from the left, before the change.
    /// </summary>
    public IReadOnlyList<BoundStatement> Reads => _reads;

    /// <summary>
    /// Gets the place in a copy that each path leads to.
    /// </summary>
    public IReadOnlyList<BoundExpression> Targets { get; }

    /// <summary>
    /// Gets the statements that store the copies back, in reverse order, after the change.
    /// </summary>
    public IReadOnlyList<BoundStatement> Stores => _stores;

    /// <summary>
    /// Returns the number of the owner of the path at <paramref name="index"/>: that of the first path
    /// that starts at it. If that is known only when the program runs, a local holds it.
    /// </summary>
    private BoundExpression NumberOwner(IReadOnlyList<BoundExpression> paths, int index)
    {
        var first = FirstProperty(paths[index]);
        BoundExpression number = Number(index);

        // The later a path comes here, the earlier it is compared: those with the same origin before those that are only
        // likely to be the same property, and of these the first in source order.
        foreach (var i in Enumerable.Range(0, index).Reverse().OrderBy(i => HaveSameOrigin(first, FirstProperty(paths[i]))))
        {
            var other = FirstProperty(paths[i]);
            if (!IsSameProperty(first, other))
                continue;

            if (Places.AreSame(first.Receiver, other.Receiver))
                number = Places.Copy(_owners[i]);
            else if (first.Receiver is { } owner && other.Receiver is { } otherOwner && Compare(owner, otherOwner) is { } areSame)
                number = new BoundIfExpression(_syntax, areSame, Places.Copy(_owners[i]), number, TypeSymbol.Int);
        }

        if (number is not BoundIfExpression)
            return number;

        var variable = new VariableSymbol("<owner>", TypeSymbol.Int);
        _reads.Add(new BoundVariableDeclaration(_syntax, variable, number));
        return new BoundVariableExpression(_syntax, variable);
    }

    /// <summary>
    /// Copies the structs on <paramref name="path"/>, from the left, unless paths before it have done
    /// so, and returns the place that the path leads to.
    /// </summary>
    /// <param name="path">The path at <paramref name="index"/>, or a part of it from the left.</param>
    /// <param name="index">The index of the path.</param>
    /// <param name="isStored">Whether the change is stored back in what the path leads to.</param>
    private BoundExpression Copy(BoundExpression path, int index, bool isStored)
    {
        switch (path)
        {
            case BoundCallExpression { Receiver: var receiver } property when Places.IsCopyOfProperty(property):
                var setter = isStored ? Places.SetterOf(property) : null;
                var owner = receiver is null ? null : Copy(receiver, index, setter is not null && Places.ChangesOwner(setter));
                var step = FindStep(property);
                if (FindWhetherFirst(step.Readers, index, out var isFirst))
                {
                    var readFrom = owner is not null && receiver is not null && Places.IsCopyOfProperty(receiver)
                        ? Places.ReceiverOfGetter(owner, property.Function)
                        : owner;
                    _reads.Add(When(isFirst, AssignCopy(step, index, Places.Read(property, readFrom))));
                }

                if (setter is not null && FindWhetherFirst(step.Writers, index, out isFirst))
                {
                    _stores.Insert(0, When(isFirst, new BoundExpressionStatement(_syntax, new BoundCallExpression(
                        property.Syntax, setter, [CopyAt(step, index)], receiver: owner is null ? null : Places.Copy(owner)))));
                }

                return CopyAt(step, index);
            case BoundFieldExpression { Receiver: { } outer } field when Places.IsCopyOfProperty(outer):
                return new BoundFieldExpression(field.Syntax, field.Field, Copy(outer, index, isStored));
            default:
                return Places.Copy(path);
        }
    }

    /// <summary>
    /// Finds the step that reads <paramref name="property"/>, or adds it.
    /// </summary>
    private Step FindStep(BoundCallExpression property)
    {
        if (_steps.Find(step => HaveSamePath(step.Property, property)) is { } found)
            return found;

        VariableSymbol? array = null;
        if (!_owners.TrueForAll(static owner => owner is BoundLiteralExpression))
        {
            var type = new ArrayTypeSymbol(property.Type);
            array = new VariableSymbol("<copies>", type);
            _reads.Add(new BoundVariableDeclaration(_syntax, array, new BoundArrayCreationExpression(_syntax, type, _owners.Count)));
        }

        var added = new Step(property, array);
        _steps.Add(added);
        return added;
    }

    /// <summary>
    /// Adds the path at <paramref name="index"/> to <paramref name="paths"/>, which read or store a
    /// property, and finds out whether it is the first one of its owner.
    /// </summary>
    /// <param name="paths">The indexes of the paths before it.</param>
    /// <param name="index">The index of the path.</param>
    /// <param name="condition">The condition under which it is, or <see langword="null"/> if it always is.</param>
    /// <returns><see langword="false"/> if it never is.</returns>
    private bool FindWhetherFirst(List<int> paths, int index, out BoundExpression? condition)
    {
        condition = null;
        var mayBeFirst = true;
        foreach (var other in paths)
        {
            if (Places.AreSame(_owners[other], _owners[index]))
                mayBeFirst = false;
            else if ((_owners[other], _owners[index]) is not (BoundLiteralExpression, BoundLiteralExpression))
                condition = And(condition, Apply(BinaryOperatorKind.NotEquals, Places.Copy(_owners[other]), Places.Copy(_owners[index])));
        }

        paths.Add(index);
        return mayBeFirst;
    }

    private BoundStatement AssignCopy(Step step, int index, BoundExpression value)
    {
        if (step.Array is { } array)
            return new BoundElementAssignmentStatement(_syntax, new BoundVariableExpression(_syntax, array), Places.Copy(_owners[index]), value);

        var variable = new VariableSymbol("<copy>", step.Property.Type, isMutable: true);
        step.Locals.Add(NumberOf(index), variable);
        return new BoundVariableDeclaration(_syntax, variable, value);
    }

    private BoundExpression CopyAt(Step step, int index) => step.Array is { } array
        ? new BoundElementExpression(_syntax, new BoundVariableExpression(_syntax, array), Places.Copy(_owners[index]))
        : new BoundVariableExpression(_syntax, step.Locals[NumberOf(index)]);

    /// <summary>
    /// Gets the number of the owner of the path at <paramref name="index"/>, which is known.
    /// </summary>
    private int NumberOf(int index) => _owners[index] is BoundLiteralExpression { Value.BoxedValue: int number }
        ? number
        : throw new UnreachableException("The numbers of all owners are known where copies are in locals.");

    private BoundStatement When(BoundExpression? condition, BoundStatement statement) => condition is null
        ? statement
        : new BoundExpressionStatement(_syntax, new BoundIfExpression(
            _syntax, condition, new BoundBlockExpression(_syntax, [statement], value: null), @else: null, TypeSymbol.Unit));

    /// <summary>
    /// Compares two owners, which are not known to be the same.
    /// </summary>
    /// <returns>The condition under which they are, or <see langword="null"/> if they never are.</returns>
    private BoundExpression? Compare(BoundExpression left, BoundExpression right) => (left, right) switch
    {
        (BoundFieldExpression { Receiver: { } outer } a, BoundFieldExpression { Receiver: { } otherOuter } b) when a.Field == b.Field => Compare(outer, otherOuter),
        (BoundElementExpression a, BoundElementExpression b) when Places.AreSame(a.Array, b.Array) => CompareIndexes(a.Index, b.Index),
        (BoundElementExpression a, BoundElementExpression b) when Places.AreSame(a.Index, b.Index) => Compare(a.Array, b.Array),
        (BoundElementExpression a, BoundElementExpression b) => CompareIndexes(a.Index, b.Index) is { } indexes && Compare(a.Array, b.Array) is { } arrays
            ? And(arrays, indexes)
            : null,
        ({ Type.IsValueType: false }, { Type.IsValueType: false }) => OperatorTable.CompareReferences(
            _syntax, BinaryOperatorKind.ReferenceEquals, CopyToCompare(left), CopyToCompare(right)),
        _ => null,
    };

    private static BoundExpression CopyToCompare(BoundExpression reference) => reference is BoundSelfExpression { Type: DeclaredTypeSymbol type } self
        ? new BoundSelfExpression(self.Syntax, type, self.IsMutablePlace) { IsOnlyCompared = true }
        : Places.Copy(reference);

    /// <summary>
    /// Compares two indexes, which are not known to be the same. Two constants never are.
    /// </summary>
    private BoundExpression? CompareIndexes(BoundExpression left, BoundExpression right) => (left, right) is (BoundLiteralExpression, BoundLiteralExpression)
        ? null
        : Apply(BinaryOperatorKind.Equals, Places.Copy(left), Places.Copy(right));

    private BoundExpression And(BoundExpression? left, BoundExpression right) => left is null ? right : Apply(BinaryOperatorKind.And, left, right);

    private BoundExpression Apply(BinaryOperatorKind kind, BoundExpression left, BoundExpression right)
        => OperatorTable.ApplyBinary(_syntax, kind, left, right).Expression
            ?? throw new UnreachableException($"No operator '{kind}' for '{left.Type.Name}' and '{right.Type.Name}'.");

    private BoundLiteralExpression Number(int value) => new(_syntax, ConstantValue.Create(value));

    /// <summary>
    /// Gets the first property from the left on <paramref name="path"/>.
    /// </summary>
    private static BoundCallExpression FirstProperty(BoundExpression path) => path switch
    {
        BoundFieldExpression { Receiver: { } outer } => FirstProperty(outer),
        BoundCallExpression { Receiver: { } outer } when Places.IsCopyOfProperty(outer) => FirstProperty(outer),
        BoundCallExpression property => property,
        _ => throw new UnreachableException($"'{path.GetType().Name}' is not part of a copy."),
    };

    /// <summary>
    /// Gets whether the paths of two properties from their owners are the same, by their names and types, so that they can
    /// share a step. Two different properties never share a copy in it, because the numbers of their owners differ.
    /// </summary>
    /// <remarks>
    /// <see cref="IsSameProperty"/> would not do: an interface property is one with those of two unrelated classes, which
    /// are not one with each other.
    /// </remarks>
    private static bool HaveSamePath(BoundExpression left, BoundExpression right) => (left, right) switch
    {
        (BoundFieldExpression { Receiver: { } outer } a, BoundFieldExpression { Receiver: { } otherOuter } b) => a.Field == b.Field && HaveSamePath(outer, otherOuter),
        (BoundCallExpression a, BoundCallExpression b) => NameOf(a) == NameOf(b) && a.Type == b.Type && (a.Receiver, b.Receiver) switch
        {
            ({ } outer, { } otherOuter) when Places.IsCopyOfProperty(outer) && Places.IsCopyOfProperty(otherOuter) => HaveSamePath(outer, otherOuter),
            var (outer, otherOuter) => !(outer is not null && Places.IsCopyOfProperty(outer)) && !(otherOuter is not null && Places.IsCopyOfProperty(otherOuter)),
        },
        _ => false,
    };

    /// <summary>
    /// Gets whether two reads are of one property if they are of one object. An override is the same one as what it
    /// overrides, and a property is the same one as the interface property that it implements,
    /// because a call of either accessor runs that of the object. Only a call on <c>super</c> does not, so it reads
    /// another property if the class that it is in has an override of the one that it names. Where only a subclass may do so,
    /// the binder has rejected the call (see <see cref="FindUndecidedRead"/>).
    /// </summary>
    private static bool IsSameProperty(BoundCallExpression left, BoundCallExpression right) => (left.IsSuperCall, right.IsSuperCall) switch
    {
        (false, false) => CanBeSameProperty(left, right),
        (true, true) => RunningGetter(left) == RunningGetter(right),
        var (isLeftOnSuper, _) => CanBeSameProperty(left, right) && !IsOverridden(isLeftOnSuper ? left : right),
    };

    /// <summary>
    /// Gets whether two reads that do not both use <c>super</c> name one property of an object, as far as their names, types
    /// and receivers show. Overrides on <c>super</c> are not considered.
    /// </summary>
    private static bool CanBeSameProperty(BoundCallExpression left, BoundCallExpression right)
        => HaveSameOrigin(left, right) || CanBeOneThroughInterface(left, right);

    /// <summary>
    /// Gets whether two reads name one property, or overrides of one.
    /// </summary>
    private static bool HaveSameOrigin(BoundCallExpression left, BoundCallExpression right)
        => OriginOf(left.Function) == OriginOf(right.Function) || left.Property is { } a && right.Property is { } b && a.Origin == b.Origin;

    /// <summary>
    /// Gets whether two reads, at least one of which names a property of an interface, can be of one property of an object,
    /// which implements or is both.
    /// </summary>
    /// <remarks>
    /// Which class the object has may be known only when the program runs. A class of the program never has two properties of
    /// one name that code outside of it can use (rule 4.9.4). One of .NET can, by hiding the property or by implementing that
    /// of the interface explicitly, but that is known only where the type of a receiver shows it.
    /// </remarks>
    private static bool CanBeOneThroughInterface(BoundCallExpression left, BoundCallExpression right)
    {
        return NameOf(left) == NameOf(right)
            && left.Type == right.Type
            && IsPublicInstance(left)
            && IsPublicInstance(right)
            && (IsOfInterface(left), IsOfInterface(right)) switch
        {
            (true, true) => true,
            (false, true) => CanImplement(left, right),
            (true, false) => CanImplement(right, left),
            _ => false,
        };

        static bool IsPublicInstance(BoundCallExpression read)
            => read is { Receiver: not null, Function: AccessorSymbol { Visibility: Visibility.Public } or MetadataMethod { IsProtected: false } };

        // A class of the program implements no interface of .NET itself.
        static bool CanImplement(BoundCallExpression read, BoundCallExpression ofInterface) => (read.Property, ofInterface.Property) switch
        {
            (_, null) => true,
            ({ } property, { } implemented) => (read.Receiver?.Type is ClassSymbol type ? type.DotNetBaseClass : read.Receiver?.Type as MetadataTypeSymbol)
                ?.CanImplement(implemented, property) is true,
            _ => false,
        };
    }

    private static bool IsOfInterface(BoundCallExpression read)
        => read is { Function.EnclosingType.IsInterface: true } or { Property.DeclaringType.IsInterface: true };

    /// <summary>
    /// Gets whether an object of the class that <paramref name="read"/>, a read on <c>super</c>, is in has another property
    /// than the one that runs there: the class overrides it, or it is a default of an interface that a member of a base class
    /// or another interface comes before.
    /// </summary>
    private static bool IsOverridden(BoundCallExpression read)
    {
        if (read.Receiver is not { Type: ClassSymbol type })
            return false;

        var name = NameOf(read);
        return type.FindProperty(name) is not null
            || IsOfInterface(read) && read.Function is AccessorSymbol getter
                && (HasPublicProperty(type.BaseType) || RunningGetter(read) != BoundSelfExpression.FindRunning(getter, type));

        bool HasPublicProperty(TypeSymbol? baseType) => baseType switch
        {
            ClassSymbol declared => declared.FindProperty(name) is { Visibility: Visibility.Public } || HasPublicProperty(declared.BaseType),
            MetadataTypeSymbol dotNet => dotNet.FindPublicProperty(name) is not null,
            _ => false,
        };
    }

    /// <summary>
    /// Gets the getter that <paramref name="read"/>, a read on <c>super</c>, runs.
    /// </summary>
    private static FunctionSymbol RunningGetter(BoundCallExpression read)
        => read is { Receiver: BoundSelfExpression super, Function: AccessorSymbol getter } ? super.FindRunning(getter) : read.Function;

    /// <summary>
    /// Finds a read of a property that <paramref name="call"/> changes a struct in and that it also changes one in on
    /// <c>super</c>, where only the running program knows whether the two are one property: a subclass of the class that the
    /// call is in may override it.
    /// </summary>
    /// <returns>The later one of the two reads, or <see langword="null"/> if there are none.</returns>
    public static BoundCallExpression? FindUndecidedRead(BoundCallExpression call)
    {
        List<BoundCallExpression> reads = [];
        if (Places.ChangesCopyOfReceiver(call) && call.Receiver is { } receiver)
            reads.Add(FirstProperty(receiver));
        reads.AddRange(call.Arguments.Where((_, i) => Places.PassesFieldOfCopy(call, i)).Select(FirstProperty));
        return reads.Where((read, i) => reads.Take(i).Any(earlier => IsUndecided(earlier, read))).FirstOrDefault();

        static bool IsUndecided(BoundCallExpression left, BoundCallExpression right)
            => left.IsSuperCall != right.IsSuperCall
                && CanBeSameProperty(left, right)
                && (left.IsSuperCall ? left : right) is { Receiver.Type: ClassSymbol { CanBeExtended: true }, Function: var getter } read
                && getter is AccessorSymbol { Property.CanBeOverridden: true } or MetadataMethod { IsVirtual: true, IsFinal: false }
                && !IsOverridden(read);
    }

    /// <summary>
    /// Gets the name of the property that <paramref name="read"/> reads.
    /// </summary>
    public static string NameOf(BoundCallExpression read) => read switch
    {
        { Function: AccessorSymbol { Property.Name: var name } } => name,
        { Property.Name: var name } => name,
        _ => throw new UnreachableException($"'{read.Function.Name}' reads no property."),
    };

    private static FunctionSymbol OriginOf(FunctionSymbol getter)
    {
        while (getter.Overridden is { } overridden)
            getter = overridden;
        return getter;
    }

    /// <summary>
    /// A property that copies are read from, each for one owner.
    /// </summary>
    /// <param name="property">A read of the property, whose path from its owner is that of each.</param>
    /// <param name="array">The array that holds the copies, or <see langword="null"/> if each is in a local.</param>
    private sealed class Step(BoundCallExpression property, VariableSymbol? array)
    {
        public BoundCallExpression Property { get; } = property;

        public VariableSymbol? Array { get; } = array;

        /// <summary>Gets the locals that hold the copies, by the number of the owner.</summary>
        public Dictionary<int, VariableSymbol> Locals { get; } = [];

        /// <summary>Gets the indexes of the paths that read the property.</summary>
        public List<int> Readers { get; } = [];

        /// <summary>Gets the indexes of the paths that store a copy back through it.</summary>
        public List<int> Writers { get; } = [];
    }
}
