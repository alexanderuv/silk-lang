using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// The default values of interface methods that a call on a struct uses. They are computed on a copy of the struct, so one
/// that changes it loses the change (rule 4.4.1.2).
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Reports the calls on a struct that leave out an argument whose default value may change a copy of it. What a default
    /// value uses is known only once every function is bound.
    /// </summary>
    /// <param name="types">The types of the program.</param>
    /// <param name="properties">The properties at the top level.</param>
    /// <param name="functions">The functions, methods and accessors.</param>
    private void CheckDefaultValuesOnStructs(IReadOnlyList<BoundDeclaredType> types, BoundTopLevelProperties properties, IReadOnlyList<BoundFunction> functions)
    {
        if (!_typesInOrder.OfType<StructSymbol>().Any(static type => ChangingImplementationsOf(type).Any()))
            return;

        new DefaultValueOnStructChecker(this, functions).Check(types, properties);
    }

    /// <summary>
    /// Gets the members with which <paramref name="type"/> implements one of an interface and that change the struct: the
    /// <c>mutating</c> methods, and the properties with a <c>mutating</c> setter that the interface has too.
    /// </summary>
    private static IEnumerable<ValueSymbol> ChangingImplementationsOf(StructSymbol type)
        => type.Methods.Where(static method => method.IsMutating && !method.Implemented.IsEmpty)
            .Concat<ValueSymbol>(type.Properties.Where(static property => property.HasMutatingSetter && property.Implemented.Any(static implemented => implemented.HasSetter)));

    /// <summary>
    /// Finds the member that changes <paramref name="type"/> when <paramref name="function"/>, a method or accessor of an
    /// interface, is called on an object that holds the struct: the implementation if it is <c>mutating</c>, or one that the
    /// default that runs may call (see <see cref="FindChangeFrom"/>).
    /// </summary>
    /// <returns>The method or property, or <see langword="null"/> if the call does not change the struct.</returns>
    private ValueSymbol? FindChangeByCall(StructSymbol type, FunctionSymbol function)
    {
        ValueSymbol member = function is AccessorSymbol { Property: var property } ? property : function;
        if (OwnerOf(member) is not InterfaceSymbol owner || !type.IsOrImplements(owner))
            return null;

        // Nothing implements or overrides a 'private' method.
        if (function.Visibility == Visibility.Private)
            return FindChangeFrom(type, owner);

        if (HasMemberLike(type, member))
        {
            var isGetter = member is PropertySymbol && function != ((PropertySymbol)member).Setter;
            return isGetter ? null : ChangingImplementationsOf(type).FirstOrDefault(own => ImplementedBy(own).Contains(member));
        }

        return FindRunningDefault(type, member) is { } running ? FindChangeFrom(type, (InterfaceSymbol)OwnerOf(running)) : null;
    }

    /// <summary>
    /// Finds the calls to report in the code of the program.
    /// </summary>
    /// <param name="binder">The binder.</param>
    /// <param name="functions">The functions, methods and accessors of the program.</param>
    private sealed class DefaultValueOnStructChecker(Binder binder, IReadOnlyList<BoundFunction> functions) : BoundTreeWalker
    {
        private readonly Dictionary<FunctionSymbol, BoundFunction> _functions = functions.ToDictionary(static function => function.Symbol);

        // A change of a struct in a property reads the property with the same call in several places.
        private readonly HashSet<TextSpan> _reported = [];

        /// <summary>
        /// Checks the functions, <paramref name="types"/> and <paramref name="properties"/>.
        /// </summary>
        public void Check(IReadOnlyList<BoundDeclaredType> types, BoundTopLevelProperties properties)
        {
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
        public IEnumerable<(ParameterSymbol Parameter, BoundExpression Value)> DefaultValuesOfInterface(BoundCallExpression call)
        {
            if (!call.UsesDefaults
                || (call.InheritedDefaults ?? (call.Function as MethodSymbol)?.DefaultsDeclaration) is not { DeclaringType: InterfaceSymbol } declaration)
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
            if (node.Receiver?.Type is StructSymbol type)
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
                if (new ChangeOfSelfFinder(binder, this, type).Find(value) is not { } mutating)
                    continue;

                var span = ((CallExpression)call.Syntax).Callee switch
                {
                    MemberAccessExpression member => member.MemberName.Span,
                    var callee => callee.Span,
                };
                if (_reported.Add(span))
                {
                    var name = new TypeNames([type]).Of(type);
                    binder._diagnostics.Report(
                        DiagnosticDescriptors.Binder.DefaultValueChangesCopy, span, NotesAt(DeclaredAtOf(mutating), name, mutating.Name), parameter.Name, name, mutating.Name);
                }

                return;
            }
        }
    }

    /// <summary>
    /// Finds out whether a default value of an interface method changes <c>self</c> where that is an object that holds a
    /// struct. A default value cannot assign a property of <c>self</c>, so it changes the struct only through a call.
    /// </summary>
    /// <param name="binder">The binder.</param>
    /// <param name="checker">What knows the default values of the program.</param>
    /// <param name="type">The struct.</param>
    private sealed class ChangeOfSelfFinder(Binder binder, DefaultValueOnStructChecker checker, StructSymbol type) : BoundTreeWalker
    {
        // Those that the walk has reached. A default value may use itself.
        private readonly HashSet<BoundExpression> _seen = [];

        private ValueSymbol? _found;

        /// <summary>
        /// Finds the first member of the struct that <paramref name="value"/> may call and that changes the struct.
        /// </summary>
        /// <returns>The method or property, or <see langword="null"/> if there is none.</returns>
        public ValueSymbol? Find(BoundExpression value)
        {
            if (_seen.Add(value))
                Visit(value);
            return _found;
        }

        /// <inheritdoc/>
        protected internal override object? VisitCallExpression(BoundCallExpression node)
        {
            if (!IsSelf(node.Receiver))
                return base.VisitCallExpression(node);

            // The arguments run first, and then the default values of those that are left out.
            VisitList(node.Arguments);
            foreach (var (_, value) in checker.DefaultValuesOfInterface(node))
                Find(value);
            _found ??= binder.FindChangeByCall(type, node.Function);
            return null;
        }

        /// <summary>
        /// Visits any other use of the object, such as one as an argument. The code that gets it can call every member of the
        /// interface.
        /// </summary>
        protected internal override object? VisitSelfExpression(BoundSelfExpression node)
        {
            _found ??= binder.FindChangeFrom(type, (InterfaceSymbol)node.Type);
            return null;
        }

        // These call no more than the members of 'Any', which never change a struct.

        /// <inheritdoc/>
        protected internal override object? VisitStringTemplateExpression(BoundStringTemplateExpression node) => VisitOperands(node.Parts);

        /// <inheritdoc/>
        protected internal override object? VisitConcatenationExpression(BoundConcatenationExpression node) => VisitOperands(node.Operands);

        /// <inheritdoc/>
        protected internal override object? VisitBinaryExpression(BoundBinaryExpression node) => VisitOperands([node.Left, node.Right]);

        /// <inheritdoc/>
        protected internal override object? VisitTypeTestExpression(BoundTypeTestExpression node) => VisitOperands([node.Operand]);

        private object? VisitOperands(IEnumerable<BoundExpression> operands)
        {
            VisitList(operands.Where(static operand => !IsSelf(operand)));
            return null;
        }

        private static bool IsSelf(BoundExpression? value) => value switch
        {
            BoundSelfExpression => true,
            BoundConversionExpression conversion => IsSelf(conversion.Operand),
            BoundCastExpression cast => IsSelf(cast.Operand),
            _ => false,
        };
    }
}
