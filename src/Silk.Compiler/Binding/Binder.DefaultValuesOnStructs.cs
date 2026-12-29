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
using static Silk.Compiler.Binding.InheritedMembers;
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
                && _inherited.ImplementedIn(type, member).Any(implemented => implemented is not ValueMemberSymbol { HasSetter: false })),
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

        return _inherited.FindRunningMember(type, member) switch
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

    /// <summary>
    /// Checks that <paramref name="member"/>, used at <paramref name="name"/>, does not lose a change if it is a default
    /// interface member and <paramref name="receiver"/> is a struct, or reports that it may: it runs on a copy
    /// of the struct, and can call a <c>mutating</c> member of it (see <see cref="FindChangeFrom"/>).
    /// </summary>
    /// <param name="member">The method or property.</param>
    /// <param name="receiver">The value that it is used on, or <see langword="null"/> if there is none.</param>
    /// <param name="name">Where the program names the member.</param>
    /// <param name="context">The context of the use.</param>
    private bool CheckDefaultOnStruct(ValueSymbol member, BoundExpression? receiver, TextSpan name, BindingContext context)
    {
        if (receiver?.Type is not NamedTypeSymbol { IsValueType: true } type || member.ContainingType is not { IsInterface: true } named)
            return true;

        // On 'super' the member itself runs, because a struct sees every interface that it lists. An abstract one is no default,
        // which is reported where its accessors or the method are checked.
        var isOnSuper = receiver is BoundSelfExpression { SuperType: not null };
        if (isOnSuper && IsAbstract(member))
            return true;

        var ofInterface = _inherited.FindRunningDefault(type, member);
        if ((isOnSuper ? member : ofInterface) is not { } running
            || FindChangeFrom(type, running.ContainingType!) is not { } mutating)
        {
            return true;
        }

        // For a default that 'super' reaches, a call through the interface may run a member of the struct or of another interface.
        var isSameThroughInterface = running == ofInterface && !_inherited.HasMemberLike(type, member);
        var names = new TypeNames([named, type]);
        _diagnostics.Report(
            DiagnosticDescriptors.Binder.DefaultChangesCopy,
            name,
            NotesAt(DeclaredAtOf(mutating), names.Of(type), mutating.Name),
            names.Of(named),
            member.Name,
            names.Of(type),
            mutating.Name,
            isSameThroughInterface ? AdviceToUseThrough([named], receiver, changesStruct: true, context) : "");
        return false;
    }

    /// <summary>
    /// Finds the first member of <paramref name="type"/> that changes the struct and that a default in
    /// <paramref name="start"/> may call: a <c>mutating</c> implementation of a member of that interface, of one
    /// that it extends, or of one with a default that overrides a member of these and runs on the struct.
    /// </summary>
    /// <returns>The method or property, or <see langword="null"/> if there is none.</returns>
    private ValueSymbol? FindChangeFrom(NamedTypeSymbol type, NamedTypeSymbol start)
    {
        List<ValueSymbol> changing = [.. ChangingImplementationsOf(type)];
        if (changing.Count == 0)
            return null;

        HashSet<NamedTypeSymbol> reached = [];
        Stack<NamedTypeSymbol> pending = new([start]);
        while (pending.TryPop(out var next))
        {
            if (!reached.Add(next))
                continue;

            foreach (var extended in next.AllInterfaces)
                pending.Push(extended);
            foreach (var member in PublicMembersOf(next))
            {
                if (_inherited.FindRunningMember(type, member) is not { ContainingType: { IsInterface: true } declaring })
                    continue;

                pending.Push(declaring);
                foreach (var method in MethodsOf(member).OfType<MetadataMethod>())
                {
                    foreach (var (overriding, _) in OverridesInInterfacesOf(type, method))
                        pending.Push(overriding);
                }
            }
        }

        return changing.Find(member => _inherited.ImplementedIn(type, member)
            .Any(implemented => implemented is not ValueMemberSymbol { HasSetter: false } && reached.Contains(implemented.ContainingType!)));
    }
}
