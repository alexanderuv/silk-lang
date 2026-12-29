using Silk.Compiler.Symbols;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Infers the types of functions and properties from their bodies and initializers, each once and when it is first needed, and finds those
/// that depend on themselves. Where inference starts makes no difference to the result.
/// </summary>
/// <remarks>
/// The types that need each other are the strongly connected components that Tarjan's algorithm finds. While one is not complete, every type
/// in it is unknown, also that of a function whose body is bound already: it is on a cycle that is still being followed.
/// </remarks>
internal sealed class TypeInference
{
    private readonly Dictionary<ValueSymbol, Inference> _inferences = [];

    // The inferences whose component is not complete, in the order they started. Those that are running are among them.
    private readonly Stack<Inference> _open = [];

    // Those that are on a cycle.
    private readonly List<ValueSymbol> _onCycles = [];

    // The uses, bound while inferring a type, of functions and properties whose types are inferred, by where they are.
    private readonly Dictionary<TextSpan, InferenceUse> _uses = [];

    private Inference? _current;

    /// <summary>
    /// Gets whether a type is being inferred.
    /// </summary>
    public bool IsRunning => _current is not null;

    /// <summary>
    /// Infers the type of <paramref name="symbol"/>, unless that has begun before.
    /// </summary>
    /// <param name="symbol">The function or property.</param>
    /// <param name="bind">Binds the body or initializer that gives the type.</param>
    /// <param name="typeOf">Gets the type from what <paramref name="bind"/> returned, if that has not shown a cycle.</param>
    /// <returns>
    /// The type, which is <see cref="TypeSymbol.Error"/> on a cycle, or <see langword="null"/> if it is not known yet because it depends on
    /// itself through what is being inferred.
    /// </returns>
    public TypeSymbol? Infer<T>(ValueSymbol symbol, Func<T> bind, Func<T, TypeSymbol> typeOf)
    {
        if (_inferences.TryGetValue(symbol, out var known))
        {
            if (!known.IsOpen)
                return TypeSymbol.Error;

            _current!.Reach(known);
            return null;
        }

        var inference = new Inference(symbol, _inferences.Count);
        _inferences.Add(symbol, inference);
        _open.Push(inference);
        var around = _current;
        _current = inference;
        var bound = bind();
        var type = IsOnCycle(inference) ? TypeSymbol.Error : typeOf(bound);
        _current = around;

        if (inference.ReachesBack)
        {
            around!.Reach(inference);
            return null;
        }

        var isOnCycle = IsOnCycle(inference);
        while (inference.IsOpen)
        {
            var member = _open.Pop();
            member.IsOpen = false;
            if (isOnCycle)
                _onCycles.Add(member.Symbol);
        }

        return isOnCycle ? TypeSymbol.Error : type;
    }

    private bool IsOnCycle(Inference inference) => inference.ReachesBack || inference.ReachesItself || _open.Peek() != inference;

    /// <summary>
    /// Records a use at <paramref name="span"/>, in what a type is being inferred from, of <paramref name="used"/>, a function or property
    /// whose type is inferred too.
    /// </summary>
    /// <param name="span">Where the call, or the name of the property, is.</param>
    /// <param name="used">The function that is called, or the property.</param>
    /// <param name="defaultOf">The function whose default value the use is in, or <see langword="null"/>.</param>
    /// <param name="isTrial">
    /// Whether the use is bound again. That can choose another symbol, which then counts. It can also choose none, because the types that the
    /// trial inferred show an error. What the trial used still explains a cycle then.
    /// </param>
    public void AddUse(TextSpan span, ValueSymbol used, FunctionSymbol? defaultOf, bool isTrial)
    {
        if (_current is not { Symbol: var user })
            return;

        var use = new InferenceUse(user, used, span, user == defaultOf);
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
    /// The inference of the type of <paramref name="symbol"/>, the one after <paramref name="index"/> others.
    /// </summary>
    private sealed class Inference(ValueSymbol symbol, int index)
    {
        // The position of this one, and of the earliest open one that it needs, directly or through others.
        private readonly int _index = index;
        private int _earliest = index;

        public ValueSymbol Symbol { get; } = symbol;

        /// <summary>Gets or sets whether others may still turn out to be on a cycle with it.</summary>
        public bool IsOpen { get; set; } = true;

        public bool ReachesBack => _earliest < _index;

        public bool ReachesItself { get; private set; }

        /// <summary>Records that this one needs <paramref name="other"/>, which is open.</summary>
        public void Reach(Inference other)
        {
            ReachesItself |= other == this;
            _earliest = Math.Min(_earliest, other._earliest);
        }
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
