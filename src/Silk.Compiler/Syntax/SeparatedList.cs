using System.Collections;
using System.Collections.Immutable;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax.Nodes.Other;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Represents a list of nodes separated by tokens (e.g., comma-separated arguments).
/// </summary>
/// <typeparam name="T">The type of elements in the list.</typeparam>
/// <param name="items">The items in the list.</param>
/// <param name="separators">The separator tokens between the items.</param>
/// <param name="skipped">The error node holding the tokens recovery skipped after the items, before the list's closer, or <see langword="null"/>.</param>
internal readonly struct SeparatedList<T>(ImmutableArray<T> items, ImmutableArray<Token> separators, ErrorNode? skipped = null)
    : IEnumerable<T> where T : SyntaxNode
{
    private readonly ImmutableArray<T> _items = items;
    private readonly ImmutableArray<Token> _separators = separators;

    /// <summary>
    /// Gets an empty separated list.
    /// </summary>
    public static SeparatedList<T> Empty => new([], []);

    /// <summary>
    /// Gets the items in this list.
    /// </summary>
    public ImmutableArray<T> Items => _items.IsDefault ? [] : _items;

    /// <summary>
    /// Gets the separator tokens between items.
    /// </summary>
    public ImmutableArray<Token> Separators => _separators.IsDefault ? [] : _separators;

    /// <summary>
    /// Gets the tokens recovery skipped after the items, before the closer of a delimited
    /// list, as one error node, or <see langword="null"/> when none were skipped.
    /// </summary>
    public ErrorNode? Skipped { get; } = skipped;

    /// <summary>
    /// Returns this list with <paramref name="skipped"/> as the tokens skipped before its
    /// closer, for a list a shared helper such as <c>ParseSeparatedList</c> built; a list built
    /// in place takes them through the constructor.
    /// </summary>
    public SeparatedList<T> WithSkipped(ErrorNode? skipped) => new(Items, Separators, skipped);

    /// <summary>
    /// Gets the items, then <see cref="Skipped"/> when there is one, for an owner's children.
    /// </summary>
    public IEnumerable<SyntaxNode> Nodes => Skipped is null ? Items : [.. Items, Skipped];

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
