using Silk.Compiler.Binding;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;

namespace Silk.Compiler.Lowering;

/// <summary>
/// Rewrites a lowered program so that a smart-cast value of a value type stays the object that it was taken out of where it is
/// converted to a reference type, instead of being boxed again: a test never changes which object a value is (rules 6.4.1 and 7.12.2).
/// </summary>
/// <remarks>
/// It runs after flow analysis, which follows the values as the program writes them.
/// </remarks>
internal sealed class SmartCastObjects : BoundTreeRewriter
{
    // The locals read so far, among them those that hold an object that is needed.
    private readonly HashSet<VariableSymbol> _read = [];

    private SmartCastObjects()
    {
    }

    /// <summary>
    /// Returns <paramref name="program"/>, which has no errors, with every conversion of such a value rewritten.
    /// </summary>
    public static LoweredProgram Rewrite(LoweredProgram program) => program.RewriteWith(new SmartCastObjects());

    /// <summary>
    /// Converts <paramref name="value"/>, which is lowered, to <paramref name="type"/>, a reference type, so that a smart-cast value stays
    /// the object that it is, also as the value of a branch or a block. Returns <see langword="null"/> if it is or ends in no such
    /// value: a value from a variable of a type <c>T?</c> has no object, and one that the program casts to its value type is a copy.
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

            // That to 'T?', which a branch or a value next to one that may be null has. Any other changes the value.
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

    /// <summary>
    /// Replaces the conversion of a smart-cast value to a reference type with its object.
    /// </summary>
    protected internal override BoundNode VisitConversionExpression(BoundConversionExpression node)
        => !node.Type.IsValueType && Find(node.Operand, node.Type) is { } @object ? Visit(@object) : base.VisitConversionExpression(node);

    /// <inheritdoc/>
    protected internal override BoundNode VisitVariableExpression(BoundVariableExpression node)
    {
        _read.Add(node.Variable);
        return node;
    }

    /// <summary>
    /// Declares the <see cref="VariableSymbol.Object"/> of a local that the lowerer tests for null if the value of the block needs it:
    /// <c>{ let value = x; ... }</c> becomes <c>{ let object = x; let value = object as T?; ... }</c>.
    /// </summary>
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
