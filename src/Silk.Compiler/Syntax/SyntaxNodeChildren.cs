using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;

namespace Silk.Compiler.Syntax;

/// <summary>
/// Finds the children of a node by reflection, so that no type of node has to list them. They are in its public
/// properties that hold a node, an <see cref="ImmutableArray{T}"/> or a <see cref="SeparatedList{T}"/>.
/// </summary>
internal static class SyntaxNodeChildren
{
    private static readonly ConcurrentDictionary<Type, ImmutableArray<ChildProperty>> s_properties = new();

    /// <summary>
    /// Gets the children in the order in which the properties are declared, those of a base type first.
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

    private abstract record ChildProperty;

    private sealed record SingleChild(Func<SyntaxNode, SyntaxNode?> Get) : ChildProperty;

    private sealed record ChildList(Func<SyntaxNode, ImmutableArray<SyntaxNode>> Get) : ChildProperty;
}
