using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Derives a syntax node's children from its child-valued properties, so no node type
/// lists them by hand.
/// </summary>
/// <remarks>
/// A child-valued property holds a node, an <see cref="ImmutableArray{T}"/> of nodes or a
/// <see cref="SeparatedList{T}"/> of nodes. Each node type's properties are found by
/// reflection once, in declaration order, and read through cached delegates after that.
/// </remarks>
internal static class SyntaxNodeChildren
{
    private static readonly ConcurrentDictionary<Type, ImmutableArray<ChildProperty>> s_properties = new();

    /// <summary>
    /// Gets the children of <paramref name="node"/>: the nodes its child-valued properties
    /// hold, in the order the properties are declared (a base type's before its derived
    /// type's), skipping absent optional children.
    /// </summary>
    public static IEnumerable<SyntaxNode> Of(SyntaxNode node)
    {
        foreach (var property in s_properties.GetOrAdd(node.GetType(), ChildPropertiesOf))
        {
            switch (property)
            {
                case SingleChild single:
                    if (single.Get(node) is { } child)
                        yield return child;
                    break;
                case ChildList list:
                    foreach (var item in list.Get(node))
                        yield return item;
                    break;
            }
        }
    }

    private static ImmutableArray<ChildProperty> ChildPropertiesOf(Type nodeType)
        => [.. nodeType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .OrderBy(property => InheritanceDepth(property.DeclaringType!))
            .ThenBy(property => property.MetadataToken)
            .Select(property => ChildPropertyOf(nodeType, property))
            .OfType<ChildProperty>()];

    private static int InheritanceDepth(Type type)
    {
        var depth = 0;
        for (var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
            depth++;
        return depth;
    }

    private static ChildProperty? ChildPropertyOf(Type nodeType, PropertyInfo property)
    {
        var type = property.PropertyType;
        if (typeof(SyntaxNode).IsAssignableFrom(type))
            return new SingleChild(Getter<Func<SyntaxNode, SyntaxNode?>>(nameof(SingleGetter), property, nodeType));

        if (!type.IsGenericType)
            return null;

        var element = type.GetGenericArguments()[0];
        if (!typeof(SyntaxNode).IsAssignableFrom(element))
            return null;

        var definition = type.GetGenericTypeDefinition();
        var factory = definition == typeof(ImmutableArray<>) ? nameof(ArrayGetter)
            : definition == typeof(SeparatedList<>) ? nameof(SeparatedListGetter)
            : null;
        return factory is null
            ? null
            : new ChildList(Getter<Func<SyntaxNode, ImmutableArray<SyntaxNode>>>(factory, property, nodeType, element));
    }

    private static TGetter Getter<TGetter>(string factory, PropertyInfo property, params Type[] typeArguments)
        => (TGetter)typeof(SyntaxNodeChildren).GetMethod(factory, BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(typeArguments)
            .Invoke(null, [property.GetMethod!])!;

    private static Func<SyntaxNode, SyntaxNode?> SingleGetter<TNode>(MethodInfo getter) where TNode : SyntaxNode
    {
        var get = getter.CreateDelegate<Func<TNode, SyntaxNode?>>();
        return node => get((TNode)node);
    }

    private static Func<SyntaxNode, ImmutableArray<SyntaxNode>> ArrayGetter<TNode, TChild>(MethodInfo getter)
        where TNode : SyntaxNode
        where TChild : SyntaxNode
    {
        var get = getter.CreateDelegate<Func<TNode, ImmutableArray<TChild>>>();
        return node => get((TNode)node) is { IsDefault: false } items ? ImmutableArray<SyntaxNode>.CastUp(items) : [];
    }

    private static Func<SyntaxNode, ImmutableArray<SyntaxNode>> SeparatedListGetter<TNode, TChild>(MethodInfo getter)
        where TNode : SyntaxNode
        where TChild : SyntaxNode
    {
        var get = getter.CreateDelegate<Func<TNode, SeparatedList<TChild>>>();
        return node => ImmutableArray<SyntaxNode>.CastUp(get((TNode)node).Items);
    }

    /// <summary>
    /// Reads one child-valued property of a node.
    /// </summary>
    private abstract record ChildProperty;

    /// <summary>
    /// Reads a property that holds a node, or <see langword="null"/> when an optional child is absent.
    /// </summary>
    private sealed record SingleChild(Func<SyntaxNode, SyntaxNode?> Get) : ChildProperty;

    /// <summary>
    /// Reads a property that holds a list of nodes.
    /// </summary>
    private sealed record ChildList(Func<SyntaxNode, ImmutableArray<SyntaxNode>> Get) : ChildProperty;
}
