using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Uses the object that a smart-cast value was taken out of where the value is converted to a reference type, instead
/// of boxing it again. A test never changes which object a value is.
/// </summary>
internal sealed class SmartCastObjects : BoundTreeRewriter
{
    // The locals read so far, among them those that hold an object that is needed.
    private readonly HashSet<VariableSymbol> _read = [];

    private SmartCastObjects()
    {
    }

    public static LoweredProgram Rewrite(LoweredProgram program) => program.RewriteWith(new SmartCastObjects());

    /// <summary>
    /// Converts a smart-cast value to a reference type as the object that it is, or returns <see langword="null"/> if
    /// it has none. One that the program casts itself is a copy.
    /// </summary>
    public static BoundExpression? Find(BoundExpression value, TypeSymbol type)
    {
        if (!value.Type.IsValueType || value.Syntax is AsExpression)
            return null;

        switch (value)
        {
            case BoundCastExpression { Kind: CastKind.Known, Operand: var operand } cast:
                return operand.Type.IsValueType ? Find(operand, type) : new BoundCastExpression(cast.Syntax, operand, type);

            case BoundVariableExpression { Syntax: { } syntax, Variable.Object: { } @object }:
                return new BoundCastExpression(syntax, new BoundVariableExpression(syntax, @object), type);

            case BoundNotNullExpression { Operand: var operand } check:
                return Find(operand, TypeSymbol.Any) is { } tested ? new BoundCastExpression(check.Syntax, new BoundNotNullExpression(check.Syntax, tested), type) : null;

            // A conversion to 'T?', as in a branch next to one that may be null. Any other one changes the value.
            case BoundConversionExpression { Type: NullableTypeSymbol { UnderlyingType: var underlying }, Operand: var operand } when operand.Type == underlying:
                return Find(operand, type);

            case BoundIfExpression { Else: { } @else } conditional:
                var (then, otherwise) = (Find(conditional.Then, type), Find(@else, type));
                return then is null && otherwise is null ? null
                    : new BoundIfExpression(conditional.Syntax, conditional.Condition, then ?? Convert(conditional.Then), otherwise ?? Convert(@else), type);

            case BoundTryExpression attempt:
                var body = Find(attempt.Body, type);
                BoundExpression?[] handled = [.. attempt.Catches.Select(clause => Find(clause.Body, type))];
                return body is null && Array.TrueForAll(handled, static found => found is null) ? null
                    : new BoundTryExpression(
                        attempt.Syntax,
                        body ?? Convert(attempt.Body),
                        [.. attempt.Catches.Zip(handled, (clause, found) => new BoundCatchClause(clause.Syntax, clause.ExceptionType, clause.Variable, found ?? Convert(clause.Body)))],
                        attempt.Finally,
                        type);

            case BoundBlockExpression { Value: { } last } block:
                return Find(last, type) is { } found ? new BoundBlockExpression(block.Syntax, block.Statements, found) : null;

            default:
                return null;
        }

        // A branch that jumps has no value to convert.
        BoundExpression Convert(BoundExpression branch) => branch.Type.HasValue ? new BoundConversionExpression(branch, type) : branch;
    }

    protected internal override BoundNode VisitConversionExpression(BoundConversionExpression node)
        => !node.Type.IsValueType && Find(node.Operand, node.Type) is { } @object ? Visit(@object) : base.VisitConversionExpression(node);

    protected internal override BoundNode VisitVariableExpression(BoundVariableExpression node)
    {
        _read.Add(node.Variable);
        return node;
    }

    /// <summary>Declares a local for the object, if something needs it.</summary>
    /// <code>
    /// { let value = x; ... }   becomes   { let object = x; let value = object as T?; ... }
    /// </code>
    protected internal override BoundNode VisitBlockExpression(BoundBlockExpression node)
    {
        if (node is not { Statements: [BoundVariableDeclaration { Variable: { Object: { } @object, Type: NullableTypeSymbol } variable, Initializer: { } initializer } declaration] })
            return base.VisitBlockExpression(node);

        var value = RewriteOptional(node.Value);
        if (!_read.Contains(@object) || Find(initializer, @object.Type) is not { } found)
            return new BoundBlockExpression(node.Syntax, [(BoundStatement)Visit(declaration)], value);

        var syntax = declaration.Syntax;
        return new BoundBlockExpression(
            node.Syntax,
            [
                new BoundVariableDeclaration(syntax, @object, RewriteExpression(found)),
                new BoundVariableDeclaration(syntax, variable, new BoundCastExpression(syntax, new BoundVariableExpression(syntax, @object), variable.Type)),
            ],
            value);
    }
}
