using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Syntax;

namespace Silk.Compiler.Tests.Syntax;

/// <summary>
/// <see cref="SyntaxNode.Children"/> of every concrete syntax node type, each built by
/// reflection with a distinct node in every child-valued property.
/// </summary>
public sealed class SyntaxNodeChildrenTests
{
    /// <summary>
    /// The name of every concrete syntax node type.
    /// </summary>
    public static TheoryData<string> NodeTypeNames { get; } = new(ConcreteNodeTypes().Select(type => type.Name));

    [Theory]
    [MemberData(nameof(NodeTypeNames))]
    public void Children_AreTheNodesOfEveryChildValuedPropertyInDeclarationOrder(string typeName)
    {
        var type = ConcreteNodeTypes().Single(type => type.Name == typeName);
        var node = WithEveryChild(type);

        List<SyntaxNode> expected = [];
        foreach (var property in ChildValuedProperties(type))
        {
            var nodes = NodesIn(property.GetValue(node));
            Assert.True(nodes.Count > 0, $"{type.Name}.{property.Name} holds no node, so the test cannot look for it.");
            expected.AddRange(nodes);
        }

        Assert.Equal(expected, node.Children);
    }

    [Theory]
    [MemberData(nameof(NodeTypeNames))]
    public void EveryPropertyThatHoldsANode_IsChildValued(string typeName)
    {
        var type = ConcreteNodeTypes().Single(type => type.Name == typeName);

        var unsupported = PublicProperties(type)
            .Where(property => MentionsNode(property.PropertyType) && !IsChildValued(property.PropertyType))
            .Select(property => property.Name);

        Assert.Empty(unsupported);
    }

    private static IEnumerable<Type> ConcreteNodeTypes()
        => typeof(SyntaxNode).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(SyntaxNode)) && !type.IsAbstract)
            .OrderBy(type => type.Name, StringComparer.Ordinal);

    private static IEnumerable<PropertyInfo> PublicProperties(Type type)
        => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.Name != nameof(SyntaxNode.Children))
            .OrderBy(property => property.MetadataToken);

    private static IEnumerable<PropertyInfo> ChildValuedProperties(Type type)
        => PublicProperties(type).Where(property => IsChildValued(property.PropertyType));

    /// <summary>
    /// Whether a property of type <paramref name="type"/> holds child nodes: a node, or a
    /// sequence of nodes.
    /// </summary>
    private static bool IsChildValued(Type type)
        => typeof(SyntaxNode).IsAssignableFrom(type) || typeof(IEnumerable<SyntaxNode>).IsAssignableFrom(type);

    private static bool MentionsNode(Type type)
        => typeof(SyntaxNode).IsAssignableFrom(type) || type.GetGenericArguments().Any(MentionsNode);

    private static List<SyntaxNode> NodesIn(object? value) => value switch
    {
        SyntaxNode node => [node],
        IEnumerable<SyntaxNode> nodes => [.. nodes],
        _ => [],
    };

    /// <summary>
    /// An instance of <paramref name="type"/> with a new node in every node-typed
    /// constructor parameter, and one in every list of nodes.
    /// </summary>
    private static SyntaxNode WithEveryChild(Type type)
        => Construct(type, parameterType => Leaf(ConcreteTypeFor(parameterType)));

    /// <summary>
    /// An instance of <paramref name="type"/> with no child nodes.
    /// </summary>
    private static SyntaxNode Leaf(Type type) => Construct(type, _ => null);

    private static Type ConcreteTypeFor(Type nodeType)
        => nodeType.IsAbstract ? ConcreteNodeTypes().First(nodeType.IsAssignableFrom) : nodeType;

    private static SyntaxNode Construct(Type type, Func<Type, SyntaxNode?> child)
    {
        var constructor = Assert.Single(type.GetConstructors());
        var arguments = constructor.GetParameters().Select(parameter => Argument(parameter.ParameterType, child)).ToArray();
        return (SyntaxNode)constructor.Invoke(arguments);
    }

    private static object? Argument(Type type, Func<Type, SyntaxNode?> child)
    {
        if (typeof(SyntaxNode).IsAssignableFrom(type))
            return child(type);

        if (type.IsGenericType && type.GetGenericTypeDefinition() is var definition
            && (definition == typeof(ImmutableArray<>) || definition == typeof(SeparatedList<>)))
        {
            var element = type.GetGenericArguments()[0];
            var item = typeof(SyntaxNode).IsAssignableFrom(element) ? child(element) : null;
            var factory = definition == typeof(ImmutableArray<>) ? nameof(ArrayOf) : nameof(SeparatedListOf);
            return typeof(SyntaxNodeChildrenTests).GetMethod(factory, BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(element)
                .Invoke(null, [item]);
        }

        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }

    private static ImmutableArray<T> ArrayOf<T>(T? item) => item is null ? [] : [item];

    private static SeparatedList<T> SeparatedListOf<T>(T? item) where T : SyntaxNode
        => new(item is null ? [] : [item], []);
}
