using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Rewrites a lowered program so that no code branches while the address of a variable, a field or
/// an element is on the evaluation stack, which the JIT of .NET 10 can compile wrongly (runtime
/// semantics 11.5). A value or an argument that branches is stored in a local first, together with
/// what is evaluated before it: <c>s.N = c ? 1 : 2</c> becomes <c>{ let v = c ? 1 : 2; s.N = v }</c>.
/// So is a value or an argument with a <c>try</c>, also where no address is on the stack, because nothing can be there when that
/// starts (runtime semantics 10.14). Operands of other expressions are not stored yet.
/// </summary>
/// <remarks>
/// It runs after flow analysis, just before emitting, because it takes the address of a variable
/// after the value is evaluated, and so hides that the variable had to be assigned before. When the
/// program runs, that makes no difference: a variable always has the same address. Any other address
/// is stored in a local when its turn comes, so nothing else changes its order.
/// </remarks>
internal sealed class BranchHoister : BoundTreeRewriter
{
    // How many have been visited, so that only code with one is searched for it
    private int _tryCount;

    private BranchHoister()
    {
    }

    /// <summary>
    /// Returns <paramref name="program"/>, which has no errors, with every body, initializer and parameter default rewritten.
    /// </summary>
    public static LoweredProgram Rewrite(LoweredProgram program) => program.RewriteWith(new BranchHoister());

    /// <summary>
    /// Stores a value that branches in a local if the field is one of a struct, and one with a <c>try</c> also if it is one of an object.
    /// </summary>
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

    /// <summary>
    /// Stores a value that branches in a local.
    /// </summary>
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

    /// <inheritdoc/>
    protected internal override BoundNode VisitTryExpression(BoundTryExpression node)
    {
        _tryCount++;
        return base.VisitTryExpression(node);
    }

    /// <summary>
    /// Stores the arguments up to the last one that branches, and the receiver, in locals if the
    /// address of the receiver or of an argument before that one is passed. Those up to the last one with a <c>try</c> are stored if
    /// anything is evaluated before that.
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
        var last = call.Arguments.Count - 1;
        while (last >= 0 && !IsStored(last))
            last--;
        if (last < 0)
            return call;

        var syntax = call.Syntax;
        List<BoundStatement> statements = [];
        var receiver = call.Receiver;
        // A struct that is 'self' is read when the call runs, and a call on 'super' needs it as it is.
        if (receiver is not (null or BoundSelfExpression))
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
                || containsTry && (index > 0 || call.Receiver is not null) && TryFinder.ContainsTry(call.Arguments[index]);

        bool PassesAddress(int index) => call.ParameterOf(index).ReferenceKind != ReferenceKind.None;
    }

    /// <summary>
    /// Returns a read of a new local that holds <paramref name="value"/>, whose declaration is added
    /// to <paramref name="statements"/>, or a constant or an object that is <c>self</c> itself.
    /// </summary>
    /// <param name="syntax">The syntax that the local is needed for.</param>
    /// <param name="value">The value.</param>
    /// <param name="type">The type that the value is used as, which one of type <c>Nothing</c> lacks.</param>
    /// <param name="statements">The statements that run first.</param>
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
    /// Returns a place with the same address as <paramref name="place"/>, which can be used after
    /// <paramref name="statements"/>: the place itself if its address never changes, or a new local
    /// that refers to it, whose declaration is added to them.
    /// </summary>
    /// <remarks>
    /// An address that never changes is taken after the branch and not stored in a local before it. The local would
    /// still hold the address of a variable of the method across the branch, and what exactly makes the
    /// JIT lose the change is not known.
    /// </remarks>
    private static BoundExpression StoreAddress(SyntaxNode syntax, BoundExpression place, List<BoundStatement> statements)
    {
        switch (place)
        {
            // The local that holds the value of an `in` argument without an address of its own.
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
