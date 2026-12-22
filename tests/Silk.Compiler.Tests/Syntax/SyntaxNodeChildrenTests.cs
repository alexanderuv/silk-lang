using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Syntax;

/// <summary>
/// <see cref="SyntaxNode.Children"/> of every concrete syntax node type, each built by
/// reflection with a distinct node in every child-valued property.
/// </summary>
public sealed class SyntaxNodeChildrenTests
{
    private static readonly ImmutableArray<Type> s_concreteNodeTypes = [.. typeof(SyntaxNode).Assembly.GetTypes()
        .Where(type => type.IsSubclassOf(typeof(SyntaxNode)) && !type.IsAbstract)
        .OrderBy(type => type.Name, StringComparer.Ordinal)];

    private static readonly FrozenDictionary<string, Type> s_nodeTypesByName
        = s_concreteNodeTypes.ToFrozenDictionary(type => type.Name);

    /// <summary>
    /// The name of every concrete syntax node type.
    /// </summary>
    public static TheoryData<string> NodeTypeNames { get; } = new(s_concreteNodeTypes.Select(type => type.Name));

    /// <summary>
    /// Every node the constructor was given is a child exactly once, whatever property
    /// exposes it: none is hidden, and none is exposed twice, as by an alias.
    /// </summary>
    [Theory]
    [MemberData(nameof(NodeTypeNames))]
    public void Children_AreEveryNodeTheConstructorWasGivenOnce(string typeName)
    {
        var (node, given) = WithEveryChild(s_nodeTypesByName[typeName]);

        var children = node.Children.ToList();

        Assert.Equal(given.Count, children.Count);
        Assert.Equal(
            given.ToHashSet(ReferenceEqualityComparer.Instance),
            children.ToHashSet(ReferenceEqualityComparer.Instance));
    }

    [Theory]
    [MemberData(nameof(NodeTypeNames))]
    public void Children_AreTheNodesOfEveryChildValuedPropertyInDeclarationOrder(string typeName)
    {
        var type = s_nodeTypesByName[typeName];
        var (node, _) = WithEveryChild(type);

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
        Assert.Empty(UnreadNodeProperties(s_nodeTypesByName[typeName]));
    }

    [Fact]
    public void UnreadNodeProperties_IncludeAnArrayOfNodes()
    {
        Assert.Equal([nameof(ArrayNode.Items)], UnreadNodeProperties(typeof(ArrayNode)));
    }

    [Fact]
    public void Children_OfDefaultLists_AreEmpty()
    {
        var block = new Block(default, default, default, default);

        Assert.Empty(block.Children);
    }

    [Fact]
    public void Children_OfABaseTypesProperties_ComeBeforeTheDerivedTypes()
    {
        var first = new IdentifierExpression(default(Token), typeArguments: null);
        var second = new IdentifierExpression(default(Token), typeArguments: null);

        var node = new DerivedNode(first, second);

        Assert.Equal([first, second], node.Children);
    }

    /// <summary>
    /// The public properties of <paramref name="type"/> in declaration order, a base type's
    /// before its derived type's.
    /// </summary>
    private static IEnumerable<PropertyInfo> PublicProperties(Type type)
        => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.Name != nameof(SyntaxNode.Children))
            .OrderBy(property => InheritanceDepth(property.DeclaringType!))
            .ThenBy(property => property.MetadataToken);

    private static int InheritanceDepth(Type type)
    {
        var depth = 0;
        for (var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
            depth++;
        return depth;
    }

    private static IEnumerable<PropertyInfo> ChildValuedProperties(Type type)
        => PublicProperties(type).Where(property => IsChildValued(property.PropertyType));

    /// <summary>
    /// Whether a property of type <paramref name="type"/> holds child nodes in a shape
    /// <see cref="SyntaxNode.Children"/> reads: a node, or an <see cref="ImmutableArray{T}"/>
    /// or <see cref="SeparatedList{T}"/> of nodes.
    /// </summary>
    private static bool IsChildValued(Type type)
        => typeof(SyntaxNode).IsAssignableFrom(type)
            || type is { IsGenericType: true }
                && (type.GetGenericTypeDefinition() == typeof(ImmutableArray<>) || type.GetGenericTypeDefinition() == typeof(SeparatedList<>))
                && typeof(SyntaxNode).IsAssignableFrom(type.GetGenericArguments()[0]);

    /// <summary>
    /// The names of the properties of <paramref name="type"/> that hold nodes in a shape
    /// <see cref="SyntaxNode.Children"/> does not read.
    /// </summary>
    private static IEnumerable<string> UnreadNodeProperties(Type type)
        => PublicProperties(type)
            .Where(property => MentionsNode(property.PropertyType) && !IsChildValued(property.PropertyType))
            .Select(property => property.Name);

    /// <summary>
    /// Whether <paramref name="type"/> is a node or holds nodes, as an array's elements or
    /// a generic type's arguments.
    /// </summary>
    private static bool MentionsNode(Type type)
        => typeof(SyntaxNode).IsAssignableFrom(type)
            || (type.GetElementType() is { } element && MentionsNode(element))
            || type.GetGenericArguments().Any(MentionsNode);

    private static List<SyntaxNode> NodesIn(object? value) => value switch
    {
        SyntaxNode node => [node],
        IEnumerable<SyntaxNode> nodes => [.. nodes],
        _ => [],
    };

    /// <summary>
    /// An instance of <paramref name="type"/> with a new node in every node-typed
    /// constructor parameter, and one in every list of nodes, and the nodes it was given.
    /// </summary>
    private static (SyntaxNode Node, List<SyntaxNode> Given) WithEveryChild(Type type)
    {
        List<SyntaxNode> given = [];
        var node = Construct(type, parameterType =>
        {
            var leaf = Leaf(ConcreteTypeFor(parameterType));
            given.Add(leaf);
            return leaf;
        });
        return (node, given);
    }

    /// <summary>
    /// An instance of <paramref name="type"/> with no child nodes.
    /// </summary>
    private static SyntaxNode Leaf(Type type) => Construct(type, _ => null);

    private static Type ConcreteTypeFor(Type nodeType)
        => nodeType.IsAbstract ? s_concreteNodeTypes.First(nodeType.IsAssignableFrom) : nodeType;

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

        if (MentionsNode(type))
            throw new InvalidOperationException($"A constructor parameter holds nodes as {type}, which Children does not read.");

        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }

    private static ImmutableArray<T> ArrayOf<T>(T? item) => item is null ? [] : [item];

    private static SeparatedList<T> SeparatedListOf<T>(T? item) where T : SyntaxNode
        => new(item is null ? [] : [item], []);

    /// <summary>
    /// A node type whose base declares a child property, which no compiler node does.
    /// </summary>
    private abstract class BaseNode(Expression first) : Expression
    {
        public Expression First { get; } = first;
    }

    private sealed class DerivedNode(Expression first, Expression second) : BaseNode(first)
    {
        public Expression Second { get; } = second;

        public override TextSpan Span => default;

        public override string Description => "test node";

        public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.DefaultVisit(this);
    }

    /// <summary>
    /// A node type that holds its children in an array, which <see cref="SyntaxNode.Children"/> does not read.
    /// </summary>
    private sealed class ArrayNode(Expression[] items) : Expression
    {
        public Expression[] Items { get; } = items;

        public override TextSpan Span => default;

        public override string Description => "test node";

        public override T? Accept<T>(SyntaxNodeVisitor<T> visitor) where T : default => visitor.DefaultVisit(this);
    }
}
