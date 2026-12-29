using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// Says what a call runs as that changes a struct which a property holds, because the method is <c>mutating</c> or takes a field of the
/// struct by reference.
/// </summary>
internal static class CallOnCopies
{
    /// <summary>
    /// Returns a block that calls the function of <paramref name="node"/>, with
    /// copies of the structs that it changes and that one property or more hold, and stores
    /// the copies back: <c>p.A.F(x())</c> becomes
    /// <c>{ let n = x(); var copy = p.A; let value = copy.F(n); p.A = copy; value }</c>, and
    /// <c>F(&amp;p.A.X)</c> becomes <c>{ var copy = p.A; let value = F(&amp;copy.X); p.A = copy; value }</c>.
    /// The arguments run before a copy is read. A call that changes no such struct has none: <see langword="null"/> is returned.
    /// </summary>
    public static BoundBlockExpression? Create(BoundCallExpression node)
    {
        if (!Places.ChangesCopyOfReceiver(node) && !node.Arguments.Where((_, i) => Places.PassesFieldOfCopy(node, i)).Any())
            return null;

        var syntax = node.Syntax;
        List<BoundStatement> statements = [];
        var receiver = node.Receiver is not { } owner ? null
            : Places.ChangesCopyOfReceiver(node) ? Places.StoreOwner(syntax, owner, statements)
            : Places.StoreReceiver(syntax, owner, statements);

        var stored = Places.CountToStore(node.Arguments);
        var arguments = new (int Parameter, BoundExpression Value)[node.Arguments.Count];
        List<int> changed = [];
        for (var i = 0; i < arguments.Length; i++)
        {
            var argument = node.Arguments[i];
            var parameter = node.ParameterOf(i);
            if (Places.PassesFieldOfCopy(node, i))
            {
                changed.Add(i);
                argument = Places.StoreOwner(syntax, argument, statements);
            }
            else if (parameter.TakesVariable || parameter.IsIn && Places.HasAddress(argument))
            {
                argument = Places.StoreReference(syntax, argument, statements);
            }
            else if (i < stored)
            {
                argument = Places.StoreArgument(syntax, argument, parameter.Type, statements);
            }

            arguments[i] = (node.ParameterForArgument?[i] ?? i, argument);
        }

        List<BoundExpression> paths = [.. changed.Select(i => arguments[i].Value)];
        if (Places.ChangesCopyOfReceiver(node) && receiver is not null)
            paths.Insert(0, receiver);
        var copies = new PropertyCopies(syntax, paths);
        statements.AddRange(copies.Reads);
        if (Places.ChangesCopyOfReceiver(node))
            receiver = copies.Targets[0];
        for (var i = 0; i < changed.Count; i++)
            arguments[changed[i]].Value = copies.Targets[^(changed.Count - i)];

        // The sort is stable, so the arguments of a vararg parameter keep their order.
        (int Parameter, BoundExpression Value)[] ordered = [.. arguments.OrderBy(static argument => argument.Parameter)];
        var call = node.With(
            [.. ordered.Select(static argument => argument.Value)],
            [.. ordered.Select(static argument => argument.Parameter)],
            receiver);
        if (call.Type == TypeSymbol.Unit)
            return new BoundBlockExpression(syntax, [.. statements, new BoundExpressionStatement(syntax, call), .. copies.Stores], value: null);

        // Nothing is stored back after a call that never returns.
        if (call.NeverReturns)
            return new BoundBlockExpression(syntax, statements, call);

        var value = new VariableSymbol("<value>", call.Type);
        return new BoundBlockExpression(
            syntax, [.. statements, new BoundVariableDeclaration(syntax, value, call), .. copies.Stores], new BoundVariableExpression(syntax, value));
    }
}
