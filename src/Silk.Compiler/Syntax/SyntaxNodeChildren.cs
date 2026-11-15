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
    /// hold, in the order the properties are declared, skipping absent optional children.
    /// </summary>
    public static IEnumerable<SyntaxNode> Of(SyntaxNode node)
    {
        foreach (var property in s_properties.GetOrAdd(node.GetType(), ChildPropertiesOf))
        {
            if (property.Single is { } single)
            {
                if (single(node) is { } child)
                    yield return child;
            }
            else
            {
                foreach (var child in property.Many!(node))
                    yield return child;
            }
        }
    }

    private static ImmutableArray<ChildProperty> ChildPropertiesOf(Type nodeType)
        => [.. nodeType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .OrderBy(property => property.MetadataToken)
            .Select(property => ChildPropertyOf(nodeType, property))
            .OfType<ChildProperty>()];

    private static ChildProperty? ChildPropertyOf(Type nodeType, PropertyInfo property)
    {
        var type = property.PropertyType;
        if (typeof(SyntaxNode).IsAssignableFrom(type))
            return new ChildProperty(Getter<Func<SyntaxNode, SyntaxNode?>>(nameof(SingleGetter), property, nodeType), null);

        if (!type.IsGenericType || type.GetGenericArguments()[0] is not { } element
            || !typeof(SyntaxNode).IsAssignableFrom(element))
            return null;

        var definition = type.GetGenericTypeDefinition();
        var factory = definition == typeof(ImmutableArray<>) ? nameof(ArrayGetter)
            : definition == typeof(SeparatedList<>) ? nameof(SeparatedListGetter)
            : null;
        return factory is null
            ? null
            : new ChildProperty(null, Getter<Func<SyntaxNode, ImmutableArray<SyntaxNode>>>(factory, property, nodeType, element));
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
        return node => ImmutableArray<SyntaxNode>.CastUp(get((TNode)node));
    }

    private static Func<SyntaxNode, ImmutableArray<SyntaxNode>> SeparatedListGetter<TNode, TChild>(MethodInfo getter)
        where TNode : SyntaxNode
        where TChild : SyntaxNode
    {
        var get = getter.CreateDelegate<Func<TNode, SeparatedList<TChild>>>();
        return node => ImmutableArray<SyntaxNode>.CastUp(get((TNode)node).Items);
    }

    /// <summary>
    /// Reads one child-valued property: <see cref="Single"/> for a property that holds a
    /// node, <see cref="Many"/> for one that holds a list of nodes.
    /// </summary>
    private readonly record struct ChildProperty(
        Func<SyntaxNode, SyntaxNode?>? Single,
        Func<SyntaxNode, ImmutableArray<SyntaxNode>>? Many);
}
