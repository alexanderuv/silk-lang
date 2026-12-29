using System.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Text;

namespace Silk.Compiler.Binding;

/// <summary>
/// Infers the types of functions and properties from their bodies and initializers, each once and when it is first needed, and finds those
/// that depend on themselves. Where inference starts makes no difference to the result.
/// </summary>
/// <remarks>
/// The types that need each other are strongly connected components. While one is not complete, every type in it is unknown, also that of a
/// function whose body is bound already: it is on a cycle that is still being followed.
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
    /// Gets whether every declaration of the program is known, so that types can be inferred.
    /// </summary>
    public bool CanInfer { get; private set; }

    /// <summary>
    /// Gets the function or property whose type is being inferred, the innermost one, or <see langword="null"/>.
    /// </summary>
    public ValueSymbol? Current => _current?.Symbol;

    /// <summary>
    /// Lets types be inferred from now on, because every declaration of the program is known.
    /// </summary>
    public void Allow() => CanInfer = true;

    /// <summary>
    /// Gets the type of <paramref name="member"/>, a method or property, for an answer that depends on it. If the type is not
    /// written, this infers it, which binds the body. That also happens when the question is only which member a name means.
    /// </summary>
    public TypeSymbol TypeOf(ValueSymbol member) => InterfaceMembers.TypeOf(member);

    /// <summary>
    /// Gets whether the types of <paramref name="members"/> are known or can be inferred now. While another type is being
    /// inferred, that could make a cycle.
    /// </summary>
    public bool CanCompare(IEnumerable<ValueSymbol> members) => CanInfer && Current is null || members.All(InterfaceMembers.IsTypeKnown);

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
    /// <param name="typeOf">Gets the type from what <paramref name="bind"/> returned, if that has not shown a cycle.</param>
    public void Infer<T>(ValueSymbol symbol, InferredType type, bool isTrial, Func<T> bind, Func<T, TypeSymbol> typeOf)
    {
        if (_inferences.TryGetValue(symbol, out var open))
        {
            if (open == _current && isTrial)
                return;

            open.ReadsItself |= open == _current;
            _components.Reach(open);
            return;
        }

        Debug.Assert(CanInfer, "A body can use what is not declared yet.");
        var inference = new Inference(symbol, type);
        _inferences.Add(symbol, inference);
        _components.Enter(inference);
        var around = _current;
        _current = inference;
        var bound = bind();
        var found = inference.ReadsItself || !_components.IsAlone(inference) ? TypeSymbol.Error : typeOf(bound);
        _current = around;

        var component = _components.Leave(inference);
        var isOnCycle = inference.ReadsItself || component.Count > 1;
        foreach (var member in component)
        {
            member.Type.Complete(isOnCycle ? TypeSymbol.Error : found);
            if (isOnCycle)
                _onCycles.Add(member.Symbol);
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
    /// The inference of <paramref name="type"/>, that of <paramref name="symbol"/>.
    /// </summary>
    private sealed class Inference(ValueSymbol symbol, InferredType type)
    {
        public ValueSymbol Symbol { get; } = symbol;

        public InferredType Type { get; } = type;

        /// <summary>Gets or sets whether the body or initializer needs its own type.</summary>
        public bool ReadsItself { get; set; }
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
