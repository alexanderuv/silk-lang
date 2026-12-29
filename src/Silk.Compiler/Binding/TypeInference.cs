using Silk.Compiler.Symbols;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Infers the types of functions and properties from their bodies and initializers, each when it is first needed, and finds those that
/// depend on themselves. Where inference starts makes no difference to the result.
/// </summary>
/// <remarks>
/// The types that need each other are strongly connected components. While one is not complete, every type in it is unknown, also that of a
/// function whose body is bound already: it is on a cycle that is still being followed.
/// <para>
/// A type with a <see cref="InferredType.TypeOnCycle"/> breaks a cycle. Once it is complete, the others on the cycle are inferred
/// anew, because what was bound took it for unknown.
/// </para>
/// </remarks>
internal sealed class TypeInference
{
    private readonly Dictionary<ValueSymbol, Inference> _inferences = [];

    private readonly StronglyConnectedComponents<Inference> _components = new();

    // Those that are on a cycle.
    private readonly List<ValueSymbol> _onCycles = [];

    // The uses, bound while inferring a type, of functions and properties whose types are inferred, by where they are.
    private readonly Dictionary<TextSpan, InferenceUse> _uses = [];

    private Inference? _current;

    /// <summary>
    /// Gets the function or property whose type is being inferred, the innermost one, or <see langword="null"/>.
    /// </summary>
    public ValueSymbol? Current => _current?.Symbol;

    /// <summary>
    /// Infers the type of <paramref name="symbol"/> for a read of it, and completes <paramref name="type"/>: with the error type on a cycle.
    /// If the type depends on one that is still being inferred, all those that need each other are completed together, later.
    /// </summary>
    /// <param name="symbol">The function or property.</param>
    /// <param name="type">Its type, which is not known yet.</param>
    /// <param name="isTrial">
    /// Whether the read is in a trial. The binding that is kept reads the type again if it needs it, so a read of the body's own type counts
    /// only there. What another body has read is final.
    /// </param>
    /// <param name="bind">Binds the body or initializer that gives the type.</param>
    /// <param name="typeOf">
    /// Gets the type from what <paramref name="bind"/> returned, if that has not shown a cycle or the type can break one. It returns
    /// <see langword="null"/> if that depends on a type which is not known.
    /// </param>
    /// <param name="forget">Drops what <paramref name="bind"/> made, because types that it took for unknown are known now.</param>
    public void Infer<T>(ValueSymbol symbol, InferredType type, bool isTrial, Func<T> bind, Func<T, TypeSymbol?> typeOf, Action forget)
    {
        if (_inferences.TryGetValue(symbol, out var open))
        {
            if (open == _current && isTrial && type.TypeOnCycle is null)
                return;

            open.ReadsItself |= open == _current;
            _components.Reach(open);
            return;
        }

        IReadOnlyList<Inference> component;
        do
        {
            var inference = new Inference(symbol, type, forget, _current);
            _inferences.Add(symbol, inference);
            _components.Enter(inference);
            _current = inference;
            var bound = bind();
            var isOnCycle = inference.ReadsItself || !_components.IsAlone(inference);
            inference.Found = isOnCycle && type.TypeOnCycle is null ? null : typeOf(bound);
            _current = inference.Around;
            component = _components.Leave(inference);
            Complete(component);
        }
        while (component.Count > 0 && !type.IsKnown);
    }

    /// <summary>
    /// Leaves the type that is being inferred now for later, because it cannot be inferred this deep inside the others: the outermost of
    /// them that can break a cycle counts as one that it depends on, so that it is inferred anew once that one is known.
    /// </summary>
    /// <returns>Whether there is such a type.</returns>
    public bool TryPostpone()
    {
        Inference? outermost = null;
        for (var inference = _current; inference is not null; inference = inference.Around)
        {
            if (inference.Type.TypeOnCycle is not null)
                outermost = inference;
        }

        if (outermost is not null)
            _components.Reach(outermost);
        return outermost is not null;
    }

    /// <summary>
    /// Completes the types of <paramref name="component"/>, or if some of them can break the cycle, only those. If bodies show another type
    /// than the <see cref="InferredType.TypeOnCycle"/> although the rest is unknown, only the types that are shown are completed, because
    /// the others can depend on them. The rest is then to be inferred anew.
    /// </summary>
    private void Complete(IReadOnlyList<Inference> component)
    {
        if (component is [{ ReadsItself: false } single])
        {
            single.Type.Complete(single.Found ?? TypeSymbol.Error);
            return;
        }

        var breaking = component.Where(static member => member.Type.TypeOnCycle is not null).ToList();
        if (breaking.Count == 0)
        {
            foreach (var member in component)
            {
                member.Type.Complete(TypeSymbol.Error);
                _onCycles.Add(member.Symbol);
            }

            return;
        }

        var shown = breaking.FindAll(static member => member.Found is not null);
        foreach (var member in shown.Exists(static member => member.Found != member.Type.TypeOnCycle) ? shown : breaking)
            member.Type.Complete(member.Found ?? member.Type.TypeOnCycle!);
        foreach (var member in component)
        {
            _inferences.Remove(member.Symbol);
            member.Forget();
        }
    }

    /// <summary>
    /// Records a use at <paramref name="span"/>, in what a type is being inferred from, of <paramref name="used"/>, a function or property
    /// whose type is inferred too.
    /// </summary>
    /// <param name="span">Where the call, or the name of the property, is.</param>
    /// <param name="used">The function that is called, or the property.</param>
    /// <param name="isInDefault">Whether the use is in one of the default values of the function whose type is being inferred.</param>
    /// <param name="isTrial">
    /// Whether the use is bound again. That can choose another symbol, which then counts. It can also choose none, because the types that the
    /// trial inferred show an error. What the trial used still explains a cycle then.
    /// </param>
    public void AddUse(TextSpan span, ValueSymbol used, bool isInDefault, bool isTrial)
    {
        if (_current is not { Symbol: var user })
            return;

        var use = new InferenceUse(user, used, span, isInDefault);
        if (isTrial)
            _uses.TryAdd(span, use);
        else
            _uses[span] = use;
    }

    /// <summary>
    /// Finds the functions and properties whose types depend on themselves, each with its first use, in source order, of one that uses it
    /// back, directly or through others. All types that the program needs must be inferred.
    /// </summary>
    /// <returns>
    /// The functions and properties in no particular order. There is no use if what one means depends on the type of a member that it does not
    /// mean. That can be one of an interface, whose type decides which of the members of a .NET base class that hide each other implements it,
    /// or whether it says more than a member that a class of a library leaves to its subclasses.
    /// </returns>
    public IEnumerable<(ValueSymbol Symbol, InferenceUse? Use)> FindCycles()
    {
        var usesByUser = _uses.Values.ToLookup(static use => use.User);
        return _onCycles.Select(symbol => (symbol, usesByUser[symbol]
            .OrderBy(static use => use.Span.Start)
            .FirstOrDefault(use => Reaches(use.Used, symbol, usesByUser))));
    }

    /// <summary>
    /// Gets whether <paramref name="target"/> is <paramref name="start"/> or is used by
    /// it, directly or through other uses in <paramref name="usesByUser"/>.
    /// </summary>
    private static bool Reaches(ValueSymbol start, ValueSymbol target, ILookup<ValueSymbol, InferenceUse> usesByUser)
    {
        HashSet<ValueSymbol> seen = [start];
        Stack<ValueSymbol> pending = new([start]);
        while (pending.TryPop(out var symbol))
        {
            if (symbol == target)
                return true;

            foreach (var use in usesByUser[symbol])
            {
                if (seen.Add(use.Used))
                    pending.Push(use.Used);
            }
        }

        return false;
    }

    /// <summary>
    /// The inference of <paramref name="type"/>, that of <paramref name="symbol"/>, inside <paramref name="around"/>, if any. What it bound
    /// is dropped by <paramref name="forget"/>.
    /// </summary>
    private sealed class Inference(ValueSymbol symbol, InferredType type, Action forget, Inference? around)
    {
        public ValueSymbol Symbol { get; } = symbol;

        public InferredType Type { get; } = type;

        public Action Forget { get; } = forget;

        public Inference? Around { get; } = around;

        /// <summary>Gets or sets whether the body or initializer needs its own type.</summary>
        public bool ReadsItself { get; set; }

        /// <summary>Gets or sets the type that the body or initializer shows, or <see langword="null"/> if a type that is not known decides.</summary>
        public TypeSymbol? Found { get; set; }
    }
}

/// <summary>
/// A use, bound while inferring the type of <paramref name="User"/>, of
/// <paramref name="Used"/>, whose type is inferred too.
/// </summary>
/// <param name="User">The function or property whose body or initializer the use is in.</param>
/// <param name="Used">The function that is called, or the property.</param>
/// <param name="Span">Where the call, or the name of the property, is.</param>
/// <param name="IsInDefault">Whether the use is in one of the default values of a function.</param>
internal sealed record InferenceUse(ValueSymbol User, ValueSymbol Used, TextSpan Span, bool IsInDefault);
