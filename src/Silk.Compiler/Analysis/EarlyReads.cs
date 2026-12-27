using System.Runtime.InteropServices;
using Silk.Compiler.Binding;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Analysis;

/// <summary>
/// Finds the initializers at the top level that use a function which reads a property declared after theirs, so that it
/// still is zero or null (rule 4.22.7). <see cref="FlowAnalysis"/> records what each piece of code uses while it follows
/// it, so no code is walked again here.
/// </summary>
/// <remarks>
/// A use counts for the member that it names, as that is declared: an override that may run instead is not followed. It only
/// leaves the advice out, where moving the property could make that override read or assign a property too early.
/// </remarks>
internal sealed class EarlyReads
{
    // What each function and constructor runs, by its symbol, a default value by its parameter, and the initializers of a
    // type by the type.
    private readonly Dictionary<Symbol, Code> _code = [];

    // The properties at the top level with an initializer, in source order, each with what it runs.
    private readonly List<(PropertySymbol Property, Code Code)> _initializers = [];
    private readonly Dictionary<PropertySymbol, int> _positions = [];

    // For a property that moving was considered for, the position of the last one before it that must stay before it.
    private readonly Dictionary<PropertySymbol, int> _lastNeeded = [];

    private ILookup<string, Code>? _members;

    /// <summary>
    /// Gets where to record what <paramref name="owner"/> runs: a function, a constructor, a parameter with a default value,
    /// or a type, for its property initializers and <c>init</c> blocks.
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
    /// Reports each use in an initializer of a function that reads a later property, once for each such property. All of the
    /// program has been recorded.
    /// </summary>
    public void Report(DiagnosticBag diagnostics)
    {
        var reads = FindReads();
        foreach (var (initialized, code) in _initializers)
        {
            HashSet<(TextSpan Use, PropertySymbol Property)> reported = [];
            foreach (var call in code.Calls)
            {
                if (FindUse(call) is not var (name, span))
                    continue;

                var early = CodeRunBy(call).SelectMany(run => reads[run]).Where(property => IsInitializedAfter(property, initialized));
                foreach (var property in early.OrderBy(property => _positions[property]))
                {
                    if (!reported.Add((span, property)))
                        continue;

                    var advice = CanMoveAbove(property, initialized) ? $"; declare '{property.Name}' above '{initialized.Name}'" : "";
                    diagnostics.Report(DiagnosticDescriptors.Binder.TopLevelPropertyReadBeforeInitialized, span, name, property.Name, advice);
                }
            }
        }
    }

    /// <summary>
    /// Finds the properties at the top level whose backing fields the code that the initializers use reads, itself or through
    /// what it uses.
    /// </summary>
    private Dictionary<Code, IReadOnlySet<PropertySymbol>> FindReads()
    {
        Dictionary<Code, IReadOnlySet<PropertySymbol>> reads = [];
        var components = StronglyConnectedComponents<Code>.Find(_initializers.SelectMany(static initializer => initializer.Code.Calls).SelectMany(CodeRunBy), CodeRunBy);

        // Code that uses itself through other code reads what that does. What a component leads to has a lower number.
        foreach (var component in components.GroupBy(static entry => entry.Value, static entry => entry.Key).OrderBy(static component => component.Key))
        {
            HashSet<IReadOnlySet<PropertySymbol>> parts = [];
            foreach (var code in component)
            {
                parts.Add(code.Reads);
                parts.UnionWith(CodeRunBy(code).Where(run => components[run] != component.Key).Select(run => reads[run]));
            }

            // Most code adds nothing to what it uses, and shares its set.
            parts.RemoveWhere(static part => part.Count == 0);
            var all = parts.Count == 1 ? parts.Single() : parts.SelectMany(static part => part).ToHashSet();
            foreach (var code in component)
                reads.Add(code, all);
        }

        return reads;
    }

    /// <summary>
    /// Gets whether <paramref name="property"/> has an initializer that runs after that of <paramref name="initialized"/>. After
    /// an error that leaves open how it gets its value, it counts as if it had none.
    /// </summary>
    private bool IsInitializedAfter(PropertySymbol property, PropertySymbol initialized)
        => _positions.TryGetValue(property, out var position)
            && position > _positions[initialized]
            && !property.MayLackBackingField
            && !property.HasUnknownAccessors
            && property.Modifiers.All(static modifier => modifier.Kind != ModifierKind.Const);

    /// <summary>
    /// Gets whether <paramref name="property"/> can be declared above <paramref name="initialized"/>, an earlier one: its
    /// initializer needs neither that one nor one between the two.
    /// </summary>
    private bool CanMoveAbove(PropertySymbol property, PropertySymbol initialized)
    {
        if (!_lastNeeded.TryGetValue(property, out var last))
            _lastNeeded.Add(property, last = FindLastNeeded(property));
        return last < _positions[initialized];
    }

    /// <summary>
    /// Finds the last property before <paramref name="property"/> that the initializer of <paramref name="property"/> may read,
    /// or assign, which the initializer of that one would undo if it ran later.
    /// </summary>
    /// <returns>Its position, -1 if there is none, or the one of <paramref name="property"/> if an error hides what runs.</returns>
    private int FindLastNeeded(PropertySymbol property)
    {
        var position = _positions[property];
        var last = -1;
        HashSet<Code> seen = [_initializers[position].Code];
        Queue<Code> next = new(seen);
        while (next.TryDequeue(out var code))
        {
            if (code.HasError)
                return position;

            foreach (var used in code.Reads.Concat(code.Writes))
            {
                if (_positions.TryGetValue(used, out var other) && other < position)
                    last = Math.Max(last, other);
            }

            // Any member of the name may be the override that runs.
            var overrides = code.Calls.Where(static call => call.Function.IsVirtual).SelectMany(call => MembersNamed(NameOf(call.Function)));
            foreach (var run in CodeRunBy(code).Concat(overrides))
            {
                if (seen.Add(run))
                    next.Enqueue(run);
            }
        }

        return last;
    }

    private IEnumerable<Code> MembersNamed(string name)
    {
        _members ??= _code.Where(static entry => entry.Key is MethodSymbol or AccessorSymbol)
            .ToLookup(static entry => NameOf((FunctionSymbol)entry.Key), static entry => entry.Value);
        return _members[name];
    }

    // The name in .NET of an explicit implementation starts with the interface.
    private static string NameOf(FunctionSymbol member) => member.MetadataName[(member.MetadataName.LastIndexOf('.') + 1)..];

    private IEnumerable<Code> CodeRunBy(Code code)
        => code.Calls.SelectMany(CodeRunBy).Concat(FindCode(code.InitializersOf)).Distinct();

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

    private IEnumerable<Code> FindCode(Symbol? owner) => owner is not null && _code.TryGetValue(owner, out var code) ? [code] : [];

    /// <summary>
    /// Finds the name of what <paramref name="call"/> uses, and where the program writes it. There is none for a call that the
    /// program does not write, such as that of <c>ToString</c> in a string template.
    /// </summary>
    private static (string Name, TextSpan Span)? FindUse(BoundCallExpression call)
    {
        var name = call.Function is AccessorSymbol { Property.Name: var property } ? property : call.Function.Name;
        var (written, span) = FlowAnalysis.NameOf(call.Syntax);
        return written == name ? (name, span) : null;
    }

    /// <summary>
    /// What a piece of code uses where it can be reached.
    /// </summary>
    internal sealed class Code
    {
        /// <summary>Gets the calls, also those that the program does not write.</summary>
        public List<BoundCallExpression> Calls { get; } = [];

        /// <summary>Gets the properties at the top level whose backing fields it reads, itself or through a generated getter.</summary>
        public HashSet<PropertySymbol> Reads { get; } = [];

        /// <summary>Gets the properties at the top level whose backing fields it assigns, itself or through a generated setter.</summary>
        public HashSet<PropertySymbol> Writes { get; } = [];

        /// <summary>Gets or sets the type whose initializers a constructor runs, or <see langword="null"/>.</summary>
        public DeclaredTypeSymbol? InitializersOf { get; set; }

        /// <summary>Gets or sets whether an error hides some of what it uses.</summary>
        public bool HasError { get; set; }

        /// <summary>
        /// Records <paramref name="call"/>.
        /// </summary>
        public void Add(BoundCallExpression call)
        {
            Calls.Add(call);
            if (call.Function is AccessorSymbol { IsGenerated: true, Property: { IsStatic: true } property })
                (call.Function == property.Getter ? Reads : Writes).Add(property);
        }
    }
}
