using System.Runtime.InteropServices;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Analysis;

/// <summary>
/// Finds the initializers at the top level that use a function which reads the property being initialized or a later one,
/// which still is zero or null. <see cref="FlowAnalysis"/> records what each piece of code uses while it
/// follows it, so no code is walked again here.
/// </summary>
/// <remarks>
/// A use counts for the member that it names, as that is declared: an override that may run instead is not followed, nor is an
/// <c>Equals</c> or <c>ToString</c> that only an operator, a string template or .NET code runs. They only leave the advice out,
/// where they could use a property that the advice would move, or would move another one past. What code changes in an
/// object does not count there.
/// </remarks>
internal sealed class EarlyReads
{
    // What each function and constructor runs, by its symbol, a default value by its parameter, and the initializers of a
    // type by the type.
    private readonly Dictionary<Symbol, Code> _code = [];

    // The properties at the top level with an initializer, in source order, each with what it runs.
    private readonly List<(PropertySymbol Property, Code Code)> _initializers = [];
    private readonly Dictionary<PropertySymbol, int> _positions = [];

    // What FindLastNeeded finds, once it is needed.
    private int[]? _lastNeeded;

    /// <summary>
    /// Gets where to record what <paramref name="owner"/> runs: a function, a constructor, a parameter with a default value,
    /// or a type, for its property initializers and <c>init</c> blocks. A constructor that runs those also has the type in
    /// <see cref="Code.Runs"/>.
    /// </summary>
    public Code CodeOf(Symbol owner) => CollectionsMarshal.GetValueRefOrAddDefault(_code, owner, out _) ??= new Code();

    /// <summary>
    /// Adds the initializer of <paramref name="property"/>, one at the top level, after those before it, and gets where to
    /// record what it runs.
    /// </summary>
    public Code AddInitializer(PropertySymbol property)
    {
        var code = new Code();
        _positions.Add(property, _initializers.Count);
        _initializers.Add((property, code));
        return code;
    }

    /// <summary>
    /// Reports each use in an initializer of a function that reads the property being initialized or a later one, once for
    /// each such property. All of the program has been recorded.
    /// </summary>
    public void Report(DiagnosticBag diagnostics)
    {
        var reads = Collect(FindComponents(CodeRunBy), CodeRunBy, static code => code.Reads);
        foreach (var (initialized, code) in _initializers)
        {
            HashSet<(TextSpan Use, PropertySymbol Property)> reported = [];
            foreach (var call in code.Calls)
            {
                if (FindUse(call) is not var (name, span))
                    continue;

                var early = CodeRunBy(call).SelectMany(run => reads[run]).Where(property => IsReadTooEarly(property, initialized));
                foreach (var property in early.OrderBy(property => _positions[property]))
                {
                    if (!reported.Add((span, property)))
                        continue;

                    var advice = CanDeclareAbove(property, initialized) ? $"; declare '{property.Name}' above '{initialized.Name}'" : "";
                    diagnostics.Report(DiagnosticDescriptors.Binder.TopLevelPropertyReadBeforeInitialized, span, name, property.Name, advice);
                }
            }
        }
    }

    /// <summary>
    /// Gets whether <paramref name="property"/> can be declared above <paramref name="initialized"/>, an earlier one, so that each
    /// initializer still finds what it needs. All of the program has been recorded, but an initializer without a type, because of an
    /// error, is not among those here.
    /// </summary>
    public bool CanDeclareAbove(PropertySymbol property, PropertySymbol initialized)
        => property != initialized
            && _positions.TryGetValue(property, out var position)
            && (_lastNeeded ??= FindLastNeeded())[position] < _initializers.Count(other => other.Property.DeclaredAt.Start < initialized.DeclaredAt.Start);

    /// <summary>
    /// Finds which code that the initializers lead to uses itself through other code. What <paramref name="runs"/> leads to
    /// from one component has a lower number.
    /// </summary>
    private IReadOnlyDictionary<Code, int> FindComponents(Func<Code, IEnumerable<Code>> runs)
        => StronglyConnectedComponents<Code>.Find(_initializers.Select(static initializer => initializer.Code), runs);

    /// <summary>
    /// Finds, for each piece of code in <paramref name="components"/>, the properties that <paramref name="own"/> gives for it
    /// or for any code that it <paramref name="runs"/>, directly or not.
    /// </summary>
    private static Dictionary<Code, IReadOnlySet<PropertySymbol>> Collect(
        IReadOnlyDictionary<Code, int> components, Func<Code, IEnumerable<Code>> runs, Func<Code, IReadOnlySet<PropertySymbol>> own)
    {
        Dictionary<Code, IReadOnlySet<PropertySymbol>> collected = [];
        foreach (var component in components.GroupBy(static entry => entry.Value, static entry => entry.Key).OrderBy(static component => component.Key))
        {
            HashSet<IReadOnlySet<PropertySymbol>> parts = [];
            foreach (var code in component)
            {
                parts.Add(own(code));
                parts.UnionWith(runs(code).Where(run => components[run] != component.Key).Select(run => collected[run]));
            }

            // Most code adds nothing to what it runs, and shares its set.
            parts.RemoveWhere(static part => part.Count == 0);
            var all = parts.Count == 1 ? parts.Single() : parts.SelectMany(static part => part).ToHashSet();
            foreach (var code in component)
                collected.Add(code, all);
        }

        return collected;
    }

    /// <summary>
    /// Gets whether <paramref name="property"/> does not have its value yet while the initializer of
    /// <paramref name="initialized"/> runs: it is that property, or its own initializer runs later. After an error that leaves
    /// open how it gets its value, it counts as if it had none.
    /// </summary>
    private bool IsReadTooEarly(PropertySymbol property, PropertySymbol initialized)
        => _positions.TryGetValue(property, out var position)
            && position >= _positions[initialized]
            && !property.MayLackBackingField
            && !property.HasUnknownAccessors
            && property.Modifiers.All(static modifier => modifier.Kind != ModifierKind.Const);

    /// <summary>
    /// Finds, for each initializer, the last one before it that must stay before it, so that its property can only be declared
    /// above one after that:
    /// <list type="bullet">
    /// <item>that of a property which it names or may read, or may assign, since the other one would undo that;</item>
    /// <item>one that may assign a property which it may use, or use one that it may assign.</item>
    /// </list>
    /// </summary>
    /// <returns>For each initializer, the position of the other one, or -1 if there is none.</returns>
    private int[] FindLastNeeded()
    {
        var members = _code.Where(static entry => entry.Key is MethodSymbol or AccessorSymbol)
            .Select(static entry => (Symbol: (FunctionSymbol)entry.Key, Code: entry.Value))
            .ToArray();
        var runByName = members.GroupBy(static member => NameOf(member.Symbol)).ToDictionary(
            static named => named.Key, static named => RunningAll(named.Select(static member => member.Code)));
        var runByDotNet = RunningAll(members.Where(static member => IsOfDotNet(member.Symbol)).Select(static member => member.Code));

        // What an error hides may use any property.
        HashSet<PropertySymbol> any = [.. _positions.Keys];
        var components = FindComponents(CodeThatMayRunBy);
        var writes = Collect(components, CodeThatMayRunBy, code => code.HasError ? any : code.Writes);
        var uses = Collect(components, CodeThatMayRunBy, code => code.HasError ? any : code.Uses);

        var needed = new int[_initializers.Count];
        Dictionary<PropertySymbol, int> lastWrites = [];
        Dictionary<PropertySymbol, int> lastUses = [];
        foreach (var (position, (_, code)) in _initializers.Index())
        {
            HashSet<PropertySymbol> used = [.. code.Names, .. uses[code]];
            // One that may use any may need a property that is not among these, because its own initializer has an error.
            needed[position] = any.IsSubsetOf(used) ? position : used.Select(property => Math.Max(Before(position, property), lastWrites.GetValueOrDefault(property, -1)))
                .Concat(writes[code].Select(property => lastUses.GetValueOrDefault(property, -1)))
                .DefaultIfEmpty(-1)
                .Max();

            foreach (var property in writes[code])
                lastWrites[property] = position;
            foreach (var property in used)
                lastUses[property] = position;
        }

        return needed;

        int Before(int position, PropertySymbol property)
            => _positions.TryGetValue(property, out var declared) && declared < position ? declared : -1;

        // Any member of the name may be the override that runs.
        IEnumerable<Code> CodeThatMayRunBy(Code code)
        {
            var overrides = code.Calls.Select(static call => call.Function)
                .Where(static function => function is { IsVirtual: true } and not MetadataMethod)
                .Select(function => runByName.GetValueOrDefault(NameOf(function)))
                .OfType<Code>();
            return CodeRunBy(code).Concat(overrides).Concat(code.MayRunOverridesOfDotNet ? [runByDotNet] : []).Distinct();
        }

        static Code RunningAll(IEnumerable<Code> runs)
        {
            var code = new Code();
            code.Runs.AddRange(runs);
            return code;
        }
    }

    // The name in .NET of an explicit implementation starts with the interface.
    private static string NameOf(FunctionSymbol member) => member.MetadataName[(member.MetadataName.LastIndexOf('.') + 1)..];

    /// <summary>
    /// Gets whether .NET code can call <paramref name="member"/>, because it is one of .NET or overrides or implements one.
    /// </summary>
    private static bool IsOfDotNet(FunctionSymbol member) => member switch
    {
        MetadataMethod or MethodSymbol { IsOverride: true, Overridden: null, Implemented.IsEmpty: true } => true,
        { Overridden: { } overridden } when IsOfDotNet(overridden) => true,
        AccessorSymbol { Property: var property } => property.Implemented.Any(implemented
            => (member == property.Getter ? implemented.GetMethod : implemented.SetMethod) is { } accessor && IsOfDotNet(accessor)),
        _ => member.Implemented.Any(IsOfDotNet),
    };

    private IEnumerable<Code> CodeRunBy(Code code)
        => code.Calls.SelectMany(CodeRunBy).Concat(code.Runs).Distinct();

    /// <summary>
    /// Gets the code of the program that <paramref name="call"/> runs: the function as it is declared, and the default values
    /// of the parameters that no argument fills.
    /// </summary>
    private IEnumerable<Code> CodeRunBy(BoundCallExpression call)
    {
        var function = call.Receiver is BoundSelfExpression self ? call.HiddenOverride ?? self.FindRunning(call.Function) : call.Function;
        return call.UsesDefaults ? FindCode(function).Concat(LeftOut().SelectMany(FindCode)) : FindCode(function);

        IEnumerable<ParameterSymbol> LeftOut()
        {
            var declaration = call.InheritedDefaults ?? (call.Function as MethodSymbol)?.DefaultsDeclaration ?? call.Function;
            HashSet<int> filled = [.. Enumerable.Range(0, call.Arguments.Count).Select(index => call.ParameterForArgument?[index] ?? index)];
            return declaration.Parameters.Where((_, index) => !filled.Contains(index));
        }
    }

    private IEnumerable<Code> FindCode(Symbol owner) => _code.TryGetValue(owner, out var code) ? [code] : [];

    /// <summary>
    /// Finds the name of what <paramref name="call"/> uses, and where the program writes it. There is none for a call that the
    /// program does not write, such as that of <c>ToString</c> in a string template. An import may give a type another name.
    /// </summary>
    private static (string Name, TextSpan Span)? FindUse(BoundCallExpression call)
    {
        var name = call.Function is AccessorSymbol { Property.Name: var property } ? property : call.Function.Name;
        var (written, span) = ObjectConstruction.NameOf(call.Syntax);
        return written == name || call is { Function: ConstructorSymbol, Syntax: CallExpression } ? (name, span) : null;
    }

    /// <summary>
    /// What a piece of code uses where it can be reached. The properties are those at the top level.
    /// </summary>
    internal sealed class Code
    {
        /// <summary>Gets the calls, also those that the program does not write.</summary>
        public List<BoundCallExpression> Calls { get; } = [];

        /// <summary>Gets the code that it runs besides that of its calls.</summary>
        public List<Code> Runs { get; } = [];

        /// <summary>Gets the properties whose backing fields it reads, itself or through a generated getter.</summary>
        public HashSet<PropertySymbol> Reads { get; } = [];

        /// <summary>Gets the properties whose backing fields it assigns, itself or through a generated setter.</summary>
        public HashSet<PropertySymbol> Writes { get; } = [];

        /// <summary>Gets the <see cref="Reads"/> and the <see cref="Writes"/>.</summary>
        public IReadOnlySet<PropertySymbol> Uses => Writes.Count == 0 ? Reads : [.. Reads, .. Writes];

        /// <summary>Gets the properties that it names, also where it can't be reached.</summary>
        public HashSet<PropertySymbol> Names { get; } = [];

        /// <summary>
        /// Gets or sets whether it uses .NET code or a generated method, or compares objects, which can run what overrides a
        /// member of .NET.
        /// </summary>
        public bool MayRunOverridesOfDotNet { get; set; }

        /// <summary>Gets or sets whether an error hides some of what it uses.</summary>
        public bool HasError { get; set; }

        /// <summary>
        /// Records <paramref name="call"/>, which can be reached if <paramref name="isReachable"/> is <see langword="true"/>.
        /// </summary>
        public void Add(BoundCallExpression call, bool isReachable)
        {
            var property = call.Function is AccessorSymbol { Property: { IsStatic: true } named } ? named : null;
            if (property is not null)
                Names.Add(property);
            if (!isReachable)
                return;

            Calls.Add(call);
            MayRunOverridesOfDotNet |= call.Function is MetadataMethod or MethodSymbol { IsGenerated: true };
            if (property is not null && call.Function is AccessorSymbol { IsGenerated: true })
                (call.Function == property.Getter ? Reads : Writes).Add(property);
        }

        /// <summary>
        /// Records what gives the text of <paramref name="value"/> for a string template, <c>String + value</c> or <c>Print</c>. That
        /// does not depend on the type that a conversion gives the value, also in a branch, as in <see cref="Lowering.TextConversion"/>.
        /// </summary>
        public void AddTextOf(BoundExpression value, CoreTypes core)
        {
            switch (value)
            {
                case { Type.HasValue: false } or BoundTypedConstantExpression { Value: null }:
                    return;
                case BoundConversionExpression { Type.IsValueType: false, Operand: var converted }:
                    AddTextOf(converted, core);
                    return;
                case BoundIfExpression { Then: var then, Else: { } @else }:
                    AddTextOf(then, core);
                    AddTextOf(@else, core);
                    return;
                case BoundBlockExpression { Value: { } last }:
                    AddTextOf(last, core);
                    return;
                case BoundNullCoalescingExpression { Value: var left, Right: var right }:
                    AddTextOf(left, core);
                    AddTextOf(right, core);
                    return;
                case BoundWhenExpression choice:
                    AddTextOf(choice.ToConditionals(), core);
                    return;
            }

            if (core.FindTextMethod(value.Type.NonNullable) is { } toString)
                Add(new BoundCallExpression(value.Syntax!, toString, [], receiver: value), isReachable: true);
            else
                MayRunOverridesOfDotNet |= value.Type.NonNullable.ToStringConversion is not (ToStringConversion.Identity or ToStringConversion.BoolKeyword);
        }
    }
}
