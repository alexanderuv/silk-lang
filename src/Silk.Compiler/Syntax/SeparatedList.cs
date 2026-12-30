using System.Collections;
using System.Collections.Immutable;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax;

/// <summary>Nodes with the tokens that separate them, such as the arguments of a call and their commas.</summary>
internal readonly struct SeparatedList<T>(ImmutableArray<T> items, ImmutableArray<Token> separators)
    : IEnumerable<T> where T : SyntaxNode
{
    private readonly ImmutableArray<T> _items = items;
    private readonly ImmutableArray<Token> _separators = separators;

    public static SeparatedList<T> Empty => new([], []);

    public ImmutableArray<T> Items => _items.IsDefault ? [] : _items;

    public ImmutableArray<Token> Separators => _separators.IsDefault ? [] : _separators;

    public int Count => Items.Length;

    public T this[int index] => Items[index];

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)Items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
