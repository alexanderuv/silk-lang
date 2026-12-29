using System.Diagnostics.CodeAnalysis;

namespace Silk.Compiler.Binding;

/// <summary>
/// Takes back the changes of the collections that are created with it. Such a collection can only be changed so that the change is taken back,
/// and what is to be kept is in a collection of another type.
/// </summary>
internal sealed class UndoLog
{
    // What takes back each change since the outermost run began, and how many runs are open.
    private readonly Stack<Action> _changes = [];
    private int _openRuns;

    /// <summary>
    /// Runs <paramref name="run"/>, and then takes back every change that it has made. Runs can be nested.
    /// </summary>
    public T RunAndUndo<T>(Func<T> run)
    {
        var before = _changes.Count;
        _openRuns++;
        var result = run();
        while (_changes.Count > before)
            _changes.Pop()();
        _openRuns--;
        return result;
    }

    /// <summary>
    /// A value for each key.
    /// </summary>
    public sealed class Map<TKey, TValue>(UndoLog log)
        where TKey : notnull
    {
        private readonly Dictionary<TKey, TValue> _values = [];

        /// <summary>Gets how many keys have a value.</summary>
        public int Count => _values.Count;

        /// <summary>Gets the values.</summary>
        public IReadOnlyCollection<TValue> Values => _values.Values;

        /// <summary>Gets the value of <paramref name="key"/>, which has one.</summary>
        public TValue this[TKey key] => _values[key];

        /// <summary>Gets whether <paramref name="key"/> has a <paramref name="value"/>.</summary>
        public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value) => _values.TryGetValue(key, out value);

        /// <summary>Gives <paramref name="key"/> the <paramref name="value"/>.</summary>
        public void Set(TKey key, TValue value)
        {
            if (log._openRuns > 0)
                log._changes.Push(_values.TryGetValue(key, out var old) ? PutBack(key, old) : TakeOut(key));
            _values[key] = value;
        }

        /// <summary>Removes the value of <paramref name="key"/>, if there is one.</summary>
        public void Remove(TKey key)
        {
            if (_values.Remove(key, out var old) && log._openRuns > 0)
                log._changes.Push(PutBack(key, old));
        }

        // Each closure is made in a method of its own, so that nothing is allocated for a change that is kept.
        private Action PutBack(TKey key, TValue value) => () => _values[key] = value;

        private Action TakeOut(TKey key) => () => _values.Remove(key);
    }

    /// <summary>
    /// Values in the order in which they were added.
    /// </summary>
    public sealed class Sequence<T>(UndoLog log)
    {
        private readonly List<T> _values = [];

        /// <summary>Gets the values.</summary>
        public IReadOnlyList<T> Values => _values;

        /// <summary>Adds <paramref name="value"/>.</summary>
        public void Add(T value)
        {
            _values.Add(value);
            if (log._openRuns > 0)
                log._changes.Push(TakeOutLast);
        }

        private void TakeOutLast() => _values.RemoveAt(_values.Count - 1);
    }

    /// <summary>
    /// Values of which each is there once.
    /// </summary>
    public sealed class Set<T>(UndoLog log)
    {
        private readonly HashSet<T> _values = [];

        /// <summary>Gets the values.</summary>
        public IReadOnlyCollection<T> Values => _values;

        /// <summary>Gets whether <paramref name="value"/> has been added.</summary>
        public bool Contains(T value) => _values.Contains(value);

        /// <summary>Adds <paramref name="value"/>, unless it is there.</summary>
        public void Add(T value)
        {
            if (_values.Add(value) && log._openRuns > 0)
                log._changes.Push(TakeOut(value));
        }

        private Action TakeOut(T value) => () => _values.Remove(value);
    }
}
