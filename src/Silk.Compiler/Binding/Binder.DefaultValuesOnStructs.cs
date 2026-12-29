using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityRules;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The default values of interface methods that a call on a struct uses. They are computed on a copy of the struct, so one
/// that changes it loses the change.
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
        if (!_types.InOrder.OfType<StructSymbol>().Any(static type => ChangingImplementationsOf(type).Any()))
            return;

        new DefaultValueOnStructChecker(this, functions).Check(types, properties);
    }

    /// <summary>
    /// Gets what <see cref="ChangingImplementationsOf(StructSymbol)"/> does, also for a struct of another assembly.
    /// </summary>
    private IEnumerable<ValueSymbol> ChangingImplementationsOf(NamedTypeSymbol type) => type switch
    {
        StructSymbol declared => ChangingImplementationsOf(declared),
        { IsValueType: true } => MembersOf(type).Where(member
            => (member is ValueMemberSymbol { SetMethod: var setter } ? setter : (FunctionSymbol)member) is { IsMutating: true }
                && ImplementedIn(type, member).Any(implemented => implemented is not ValueMemberSymbol { HasSetter: false })),
        _ => [],
    };

    /// <summary>
    /// Gets the <see cref="StructSymbol.ChangingImplementations"/> of <paramref name="type"/> in source order.
    /// </summary>
    private static IEnumerable<ValueSymbol> ChangingImplementationsOf(StructSymbol type)
        => type.ChangingImplementations.OrderBy(static member => DeclaredAtOf(member)?.Start);

    /// <summary>
    /// Finds the member that changes <paramref name="type"/> when <paramref name="function"/>, a method or getter of an
    /// interface, is called on an object that holds the struct: the implementation if it is <c>mutating</c>, or one that the
    /// default that runs may call (see <see cref="FindChangeFrom"/>).
    /// </summary>
    /// <param name="type">The struct.</param>
    /// <param name="function">The method or getter.</param>
    /// <param name="property">The .NET property that the call reads, if it reads one.</param>
    /// <returns>The method or property, or <see langword="null"/> if the call does not change the struct.</returns>
    private ValueSymbol? FindChangeByCall(StructSymbol type, FunctionSymbol function, MetadataProperty? property)
    {
        ValueSymbol member = function is AccessorSymbol accessor ? accessor.Property : property is null ? function : property;
        if (member.ContainingType is not { IsInterface: true } owner)
            return null;

        // Nothing implements or overrides a 'private' method.
        if (function.Visibility == Visibility.Private)
            return FindChangeFrom(type, owner);

        return FindRunningMember(type, member) switch
        {
            { ContainingType: { IsInterface: true } declaring } => FindChangeFrom(type, declaring),
            MethodSymbol { IsMutating: true } own => own,
            _ => null, // A getter of a struct never changes it.
        };
    }

    /// <summary>
    /// Finds the calls to report in the code of the program.
    /// </summary>
    /// <param name="binder">The binder.</param>
    /// <param name="functions">The functions, methods and accessors of the program.</param>
    private sealed class DefaultValueOnStructChecker(Binder binder, IReadOnlyList<BoundFunction> functions) : BoundTreeWalker
    {
        private readonly Dictionary<FunctionSymbol, BoundFunction> _functions = functions.ToDictionary(static function => function.Symbol);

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
                if (new ChangeOfSelfFinder(binder, this, type).Find(value) is not { } mutating)
                    continue;

                var span = ((CallExpression)call.Syntax).Callee switch
                {
                    MemberAccessExpression member => member.MemberName.Span,
                    var callee => callee.Span,
                };
                var name = new TypeNames([type]).Of(type);
                binder._diagnostics.Report(
                    DiagnosticDescriptors.Binder.DefaultValueChangesCopy, span, NotesAt(DeclaredAtOf(mutating), name, mutating.Name), parameter.Name, name, mutating.Name);
                return;
            }
        }
    }

    /// <summary>
    /// Finds out whether a default value of an interface method may change <c>self</c> where that is an object that holds a
    /// struct. A default value cannot assign a property of <c>self</c>, but a member that it uses on <c>self</c> may change the
    /// struct. Where it uses <c>self</c> in any other way, what happens to the object is not followed, and every
    /// <c>mutating</c> implementation counts.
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
            if (node.Receiver is not BoundSelfExpression)
                return base.VisitCallExpression(node);

            // The arguments run first, and then the default values of those that are left out.
            VisitList(node.Arguments);
            foreach (var (_, value) in checker.DefaultValuesOfInterface(node))
                Find(value);
            _found ??= binder.FindChangeByCall(type, node.Function, node.Property);
            return null;
        }

        /// <summary>
        /// Visits a <c>self</c> that is not the receiver of a member.
        /// </summary>
        protected internal override object? VisitSelfExpression(BoundSelfExpression node)
        {
            _found ??= ChangingImplementationsOf(type).FirstOrDefault();
            return null;
        }
    }
}
