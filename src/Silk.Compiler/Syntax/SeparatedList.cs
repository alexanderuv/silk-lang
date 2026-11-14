using System.Collections;
using System.Collections.Immutable;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Represents a list of nodes separated by tokens (e.g., comma-separated arguments).
/// </summary>
/// <typeparam name="T">The type of elements in the list.</typeparam>
internal readonly struct SeparatedList<T> : IEnumerable<T> where T : SyntaxNode
{
    private readonly ImmutableArray<T> _items;
    private readonly ImmutableArray<Token> _separators;

    public SeparatedList(ImmutableArray<T> items, ImmutableArray<Token> separators)
    {
        _items = items;
        _separators = separators;
    }

    /// <summary>
    /// Gets an empty separated list.
    /// </summary>
    public static SeparatedList<T> Empty => new(ImmutableArray<T>.Empty, ImmutableArray<Token>.Empty);

    /// <summary>
    /// Gets the items in this list.
    /// </summary>
    public ImmutableArray<T> Items => _items.IsDefault ? ImmutableArray<T>.Empty : _items;

    /// <summary>
    /// Gets the separator tokens between items.
    /// </summary>
    public ImmutableArray<Token> Separators => _separators.IsDefault ? ImmutableArray<Token>.Empty : _separators;

    /// <summary>
    /// Gets the number of items in this list.
    /// </summary>
    public int Count => Items.Length;

    /// <summary>
    /// Gets the item at the specified index.
    /// </summary>
    public T this[int index] => Items[index];

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)Items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
