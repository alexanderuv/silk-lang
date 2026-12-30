using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Stores what branches in a local while an address is on the stack, because the JIT of .NET 10 can lose a change made
/// through that address. A <c>try</c> needs an empty stack, so what is evaluated before one is stored as well.
/// </summary>
/// <remarks><c>s.N = c ? 1 : 2</c> becomes <c>{ let v = c ? 1 : 2; s.N = v }</c>.</remarks>
internal sealed class BranchHoister : BoundTreeRewriter
{
    // How many have been visited, so that only code with one is searched for it.
    private int _tryCount;

    private BranchHoister()
    {
    }

    public static LoweredProgram Rewrite(LoweredProgram program) => program.RewriteWith(new BranchHoister());

    protected internal override BoundNode VisitFieldAssignmentStatement(BoundFieldAssignmentStatement node)
    {
        var triesBefore = _tryCount;
        var assignment = (BoundFieldAssignmentStatement)base.VisitFieldAssignmentStatement(node);
        if (assignment.Receiver is not { } receiver)
            return assignment;

        var isOfStruct = receiver.Type.IsValueType;
        if (!(isOfStruct ? BranchFinder.Branches(assignment.Value) : _tryCount > triesBefore && TryFinder.ContainsTry(assignment.Value)))
            return assignment;

        var syntax = assignment.Syntax;
        List<BoundStatement> statements = [];
        receiver = isOfStruct ? StoreAddress(syntax, receiver, statements) : StoreValue(syntax, receiver, receiver.Type, statements);
        var value = StoreValue(syntax, assignment.Value, assignment.Field.Type, statements);
        return new BoundBlockStatement(syntax, [.. statements, new BoundFieldAssignmentStatement(syntax, assignment.Field, receiver, value)]);
    }

    protected internal override BoundNode VisitSelfAssignmentStatement(BoundSelfAssignmentStatement node)
    {
        var assignment = (BoundSelfAssignmentStatement)base.VisitSelfAssignmentStatement(node);
        if (!BranchFinder.Branches(assignment.Value))
            return assignment;

        var syntax = assignment.Syntax;
        List<BoundStatement> statements = [];
        var value = StoreValue(syntax, assignment.Value, assignment.Type, statements);
        return new BoundBlockStatement(syntax, [.. statements, new BoundSelfAssignmentStatement(syntax, assignment.Type, value)]);
    }

    /// <summary>
    /// Stores the array, the index and the value up to the last one with a <c>try</c>. The element is found only after
    /// the value is evaluated, so its address is not stored.
    /// </summary>
    protected internal override BoundNode VisitElementAssignmentStatement(BoundElementAssignmentStatement node)
    {
        var triesBefore = _tryCount;
        var assignment = (BoundElementAssignmentStatement)base.VisitElementAssignmentStatement(node);
        if (_tryCount == triesBefore)
            return assignment;

        var syntax = assignment.Syntax;
        var arrayType = (ArrayTypeSymbol)assignment.Array.Type;
        List<BoundStatement> statements = [];
        return StoreOperands(syntax, [(assignment.Array, arrayType), (assignment.Index, TypeSymbol.Int), (assignment.Value, arrayType.ElementValueType)], statements)
            is [var array, var index, var value]
                ? new BoundBlockStatement(syntax, [.. statements, new BoundElementAssignmentStatement(syntax, array, index, value)])
                : assignment;
    }

    /// <summary>
    /// Stores the array and an index with a <c>try</c>. The array becomes a block that declares both, so that the
    /// element is still a place.
    /// </summary>
    protected internal override BoundNode VisitElementExpression(BoundElementExpression node)
    {
        var triesBefore = _tryCount;
        var element = (BoundElementExpression)base.VisitElementExpression(node);
        if (_tryCount == triesBefore)
            return element;

        List<BoundStatement> statements = [];
        return StoreOperands(element.Syntax, [(element.Array, element.Array.Type), (element.Index, TypeSymbol.Int)], statements) is [var array, var index]
            ? new BoundElementExpression(element.Syntax, new BoundBlockExpression(element.Syntax, statements, array), index)
            : element;
    }

    /// <summary>
    /// Stores the operands up to the last one with a <c>try</c>. Nothing is on the stack when the right one of
    /// <c>&amp;&amp;</c> or <c>||</c> is evaluated.
    /// </summary>
    protected internal override BoundNode VisitBinaryExpression(BoundBinaryExpression node)
    {
        var triesBefore = _tryCount;
        var binary = (BoundBinaryExpression)base.VisitBinaryExpression(node);
        var @operator = binary.Operator;
        if (_tryCount == triesBefore || @operator.Kind is BoundBinaryOperatorKind.LogicalAnd or BoundBinaryOperatorKind.LogicalOr)
            return binary;

        List<BoundStatement> statements = [];
        return StoreOperands(binary.Syntax, [(binary.Left, @operator.LeftType), (binary.Right, @operator.RightType)], statements, isAboveOther: @operator.IL.ComparedType is not null)
            is [var left, var right]
                ? new BoundBlockExpression(binary.Syntax, statements, new BoundBinaryExpression(binary.Syntax, left, @operator, right))
                : binary;
    }

    protected internal override BoundNode VisitConcatenationExpression(BoundConcatenationExpression node)
    {
        var triesBefore = _tryCount;
        var concatenation = (BoundConcatenationExpression)base.VisitConcatenationExpression(node);
        if (_tryCount == triesBefore)
            return concatenation;

        List<BoundStatement> statements = [];
        return StoreOperands(concatenation.Syntax, [.. concatenation.Operands.Select(static operand => (operand, TypeSymbol.String))], statements, isAboveOther: concatenation.NeedsArray)
            is { } operands
                ? new BoundBlockExpression(concatenation.Syntax, statements, new BoundConcatenationExpression(concatenation.Syntax, [.. operands]))
                : concatenation;
    }

    protected internal override BoundNode VisitTryExpression(BoundTryExpression node)
    {
        _tryCount++;
        return base.VisitTryExpression(node);
    }

    /// <summary>
    /// Stores the arguments up to the last one that branches, if an address is passed before it, or up to the last one
    /// with a <c>try</c>, if anything is on the stack before that.
    /// </summary>
    protected internal override BoundNode VisitCallExpression(BoundCallExpression node)
    {
        var triesBefore = _tryCount;
        var call = (BoundCallExpression)base.VisitCallExpression(node);
        var containsTry = _tryCount > triesBefore;
        var passesReceiverAddress = call.ReceiverPassing is ReceiverPassing.Address or ReceiverPassing.ConstrainedAddress;
        var firstAddress = passesReceiverAddress ? -1 : 0;
        while (firstAddress >= 0 && firstAddress < call.Arguments.Count && !PassesAddress(firstAddress))
            firstAddress++;
        var isAboveOther = call.Receiver is not null || call.ParameterForArgument is [> 0, ..];
        var last = call.Arguments.Count - 1;
        while (last >= 0 && !IsStored(last))
            last--;
        if (last < 0)
            return call;

        var syntax = call.Syntax;
        List<BoundStatement> statements = [];
        var receiver = call.Receiver;
        if (receiver is not null)
        {
            receiver = passesReceiverAddress
                ? StoreAddress(syntax, receiver, statements)
                : StoreValue(syntax, receiver, receiver.Type, statements);
        }

        BoundExpression[] arguments = [.. call.Arguments];
        for (var i = 0; i <= last; i++)
        {
            arguments[i] = PassesAddress(i)
                ? StoreAddress(syntax, arguments[i], statements)
                : StoreValue(syntax, arguments[i], call.ParameterOf(i).Type, statements);
        }

        return new BoundBlockExpression(syntax, statements, call.With(arguments, call.ParameterForArgument, receiver));

        bool IsStored(int index)
            => index > firstAddress && BranchFinder.Branches(call.Arguments[index])
                || containsTry && (index > 0 || isAboveOther) && TryFinder.ContainsTry(call.Arguments[index]);

        bool PassesAddress(int index) => call.ParameterOf(index).ReferenceKind != ReferenceKind.None;
    }

    /// <summary>
    /// Stores the operands up to the last one with a <c>try</c>, or returns <see langword="null"/> if each <c>try</c>
    /// starts with an empty stack anyway.
    /// </summary>
    /// <param name="operands">
    /// The operands, in the order they are evaluated in, with the types that they are used as.
    /// </param>
    /// <param name="statements">Gets the declarations of the locals.</param>
    /// <param name="isAboveOther">Whether something is pushed before the first operand.</param>
    private static BoundExpression[]? StoreOperands(
        SyntaxNode syntax, ReadOnlySpan<(BoundExpression Value, TypeSymbol Type)> operands, List<BoundStatement> statements, bool isAboveOther = false)
    {
        var first = isAboveOther ? 0 : 1;
        var last = operands.Length - 1;
        while (last >= first && !TryFinder.ContainsTry(operands[last].Value))
            last--;
        if (last < first)
            return null;

        var stored = new BoundExpression[operands.Length];
        for (var i = 0; i < stored.Length; i++)
            stored[i] = i <= last ? StoreValue(syntax, operands[i].Value, operands[i].Type, statements) : operands[i].Value;
        return stored;
    }

    /// <summary>
    /// Stores a value and returns a read of the local, or the value itself if that is a constant or an object that is
    /// <c>self</c>.
    /// </summary>
    /// <param name="type">The type that the value is used as, which one of type <c>Nothing</c> lacks.</param>
    /// <param name="statements">Gets the declaration of the local.</param>
    private static BoundExpression StoreValue(SyntaxNode syntax, BoundExpression value, TypeSymbol type, List<BoundStatement> statements)
    {
        // A constructor can only initialize 'self', not a copy of the reference to it.
        if (value is BoundLiteralExpression or BoundTypedConstantExpression or BoundSelfExpression { Type.IsValueType: false })
            return value;

        var variable = new VariableSymbol("<value>", type);
        statements.Add(new BoundVariableDeclaration(syntax, variable, value));
        return new BoundVariableExpression(syntax, variable);
    }

    /// <summary>
    /// Returns a place with the same address, which can be used after <paramref name="statements"/>. An address that
    /// never changes is not stored, because a local that holds it across the branch could make the JIT lose the change
    /// as well.
    /// </summary>
    private static BoundExpression StoreAddress(SyntaxNode syntax, BoundExpression place, List<BoundStatement> statements)
    {
        switch (place)
        {
            // The local that holds the value of an 'in' argument without an address of its own.
            case BoundBlockExpression { Value: { } value } block:
                statements.AddRange(block.Statements);
                return StoreAddress(syntax, value, statements);
            case var _ when Places.HasFixedAddress(place):
                return place;
            // The object is stored and not the address in it.
            case BoundCastExpression { Kind: CastKind.InPlace, Operand: var @object } cast:
                return new BoundCastExpression(cast.Syntax, StoreValue(syntax, @object, @object.Type, statements), cast.Type, cast.Kind);
            default:
                var variable = new VariableSymbol("<address>", place.Type, isMutable: true, isReference: true);
                statements.Add(new BoundVariableDeclaration(syntax, variable, place));
                return new BoundVariableExpression(syntax, variable);
        }
    }
}
