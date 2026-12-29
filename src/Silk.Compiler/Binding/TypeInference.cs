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
    /// Whether the read is in a trial. The body that is bound now is bound again there, which alone decides whether it reads its own type. What
    /// another body has read is final, whoever needed that body.
    /// </param>
    /// <param name="bind">Binds the body or initializer that gives the type.</param>
    /// <param name="typeOf">Gets the type from what <paramref name="bind"/> returned, if that has not shown a cycle.</param>
    public void Infer<T>(ValueSymbol symbol, InferredType type, bool isTrial, Func<T> bind, Func<T, TypeSymbol> typeOf)
    {
        var around = _current;
        if (_inferences.TryGetValue(symbol, out var open))
        {
            if (open != around || !isTrial)
                around!.Reach(open);
            return;
        }

        var inference = new Inference(symbol, type, _inferences.Count);
        _inferences.Add(symbol, inference);
        _open.Push(inference);
        _current = inference;
        var bound = bind();
        var found = IsOnCycle(inference) ? TypeSymbol.Error : typeOf(bound);
        _current = around;

        if (inference.ReachesBack)
        {
            around!.Reach(inference);
            return;
        }

        var isOnCycle = IsOnCycle(inference);
        Inference member;
        do
        {
            member = _open.Pop();
            member.Type.Complete(isOnCycle ? TypeSymbol.Error : found);
            if (isOnCycle)
                _onCycles.Add(member.Symbol);
        }
        while (member != inference);
    }

    private bool IsOnCycle(Inference inference) => inference.ReachesBack || inference.ReachesItself || _open.Peek() != inference;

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
    /// The inference of <paramref name="type"/>, that of <paramref name="symbol"/>, the one after <paramref name="index"/> others.
    /// </summary>
    private sealed class Inference(ValueSymbol symbol, InferredType type, int index)
    {
        // The position of this one, and of the earliest open one that it needs, directly or through others.
        private readonly int _index = index;
        private int _earliest = index;

        public ValueSymbol Symbol { get; } = symbol;

        public InferredType Type { get; } = type;

        public bool ReachesBack => _earliest < _index;

        public bool ReachesItself { get; private set; }

        /// <summary>Records that this one needs <paramref name="other"/>, whose component is not complete.</summary>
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
