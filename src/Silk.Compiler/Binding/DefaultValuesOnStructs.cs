using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using static Silk.Compiler.Binding.MemberNames;

namespace Silk.Compiler.Binding;

/// <summary>
/// Reports the calls on a struct that leave out an argument whose default value, one of an interface method, may change the struct. The
/// value is computed on a copy, so the change would be lost.
/// </summary>
/// <param name="diagnostics">Where they are reported.</param>
/// <param name="running">What the structs run for the members of their interfaces.</param>
/// <param name="functions">The functions, methods and accessors of the program, all of them bound.</param>
internal sealed class DefaultValuesOnStructs(DiagnosticBag diagnostics, RunningMembers running, IReadOnlyList<BoundFunction> functions) : BoundTreeWalker
{
    private readonly Dictionary<FunctionSymbol, BoundFunction> _functions = functions.ToDictionary(static function => function.Symbol);

    /// <summary>
    /// Checks the functions, <paramref name="types"/> and <paramref name="properties"/>, those at the top level.
    /// </summary>
    public void Check(IReadOnlyList<BoundDeclaredType> types, BoundTopLevelProperties properties)
    {
        if (!types.Select(static type => type.Symbol).OfType<StructSymbol>().Any(static type => type.ChangingImplementations.Any()))
            return;

        Visit(properties.Initializers);
        foreach (var type in types)
        {
            Visit(type.Initializers);
            foreach (var constructor in type.Constructors)
            {
                VisitDefaults(constructor);
                VisitOptional(constructor.Call);
                Visit(constructor.Body);
            }
        }

        foreach (var function in functions)
        {
            VisitDefaults(function);
            VisitOptional(function.Body);
        }
    }

    /// <summary>
    /// Gets the parameters that <paramref name="call"/> leaves out and that have a default value which an interface method
    /// declares, each with that value.
    /// </summary>
    private IEnumerable<(ParameterSymbol Parameter, BoundExpression Value)> DefaultValuesOfInterface(BoundCallExpression call)
    {
        if (!call.UsesDefaults
            || (call.InheritedDefaults ?? (call.Function as MethodSymbol)?.DefaultsDeclaration) is not MethodSymbol { DeclaringType: InterfaceSymbol } declaration)
        {
            yield break;
        }

        HashSet<ParameterSymbol> filled = [.. Enumerable.Range(0, call.Arguments.Count).Select(call.ParameterOf)];
        foreach (var (parameter, value) in call.Function.Parameters.Zip(_functions[declaration].Defaults))
        {
            if (value is not null && !filled.Contains(parameter))
                yield return (parameter, value);
        }
    }

    /// <inheritdoc/>
    protected internal override object? VisitCallExpression(BoundCallExpression node)
    {
        // Those of a call on an object are computed on it.
        if (node.Receiver is { Type: StructSymbol type } and not BoundCastExpression { Kind: CastKind.InPlace })
            Check(node, type);
        return base.VisitCallExpression(node);
    }

    private void VisitDefaults(BoundCallable callable)
    {
        foreach (var value in callable.Defaults)
            VisitOptional(value);
    }

    private void Check(BoundCallExpression call, StructSymbol type)
    {
        foreach (var (parameter, value) in DefaultValuesOfInterface(call))
        {
            if (new ChangeOfSelfFinder(this, running, type).Find(value) is not { } mutating)
                continue;

            var span = ((CallExpression)call.Syntax).Callee switch
            {
                MemberAccessExpression member => member.MemberName.Span,
                var callee => callee.Span,
            };
            var name = new TypeNames([type]).Of(type);
            diagnostics.Report(
                DiagnosticDescriptors.Binder.DefaultValueChangesCopy, span, NotesAt(mutating.DeclaredAt, name, mutating.Name), parameter.Name, name, mutating.Name);
            return;
        }
    }

    /// <summary>
    /// Finds out whether a default value of an interface method may change <c>self</c>, an object that holds a struct. It can do so only
    /// through a member that it uses on <c>self</c>, or where it passes <c>self</c> on.
    /// </summary>
    private sealed class ChangeOfSelfFinder(DefaultValuesOnStructs defaultValues, RunningMembers running, StructSymbol type) : BoundTreeWalker
    {
        // Those that the walk has reached. A default value may use itself.
        private readonly HashSet<BoundExpression> _seen = [];

        private MemberSymbol? _found;

        /// <summary>
        /// Finds the first member of the struct that <paramref name="value"/> may call and that changes the struct.
        /// </summary>
        public MemberSymbol? Find(BoundExpression value)
        {
            if (_seen.Add(value))
                Visit(value);
            return _found;
        }

        /// <inheritdoc/>
        protected internal override object? VisitCallExpression(BoundCallExpression node)
        {
            if (node.Receiver is not BoundSelfExpression)
                return base.VisitCallExpression(node);

            // The arguments run first, and then the default values of those that are left out.
            VisitList(node.Arguments);
            foreach (var (_, value) in defaultValues.DefaultValuesOfInterface(node))
                Find(value);
            _found ??= running.FindChangeByCall(type, node.Function, node.Property);
            return null;
        }

        /// <summary>
        /// Visits a <c>self</c> that is not the receiver of a member. What happens to the object is not followed, so every
        /// <c>mutating</c> implementation counts.
        /// </summary>
        protected internal override object? VisitSelfExpression(BoundSelfExpression node)
        {
            _found ??= type.ChangingImplementations.FirstOrDefault();
            return null;
        }
    }
}
