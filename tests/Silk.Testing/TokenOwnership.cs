using System.Collections;
using System.Collections.Immutable;
using System.Reflection;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;

namespace Silk.Testing;

/// <summary>
/// Checks which syntax node holds each token of a parsed source.
/// </summary>
internal static class TokenOwnership
{
    /// <summary>
    /// Asserts that every token the lexer reads from <paramref name="source"/> is held by
    /// exactly one node of <paramref name="root"/>: none is dropped, and none is held twice.
    /// A node holds the tokens it stores in its fields, directly or in a list.
    /// </summary>
    public static void AssertEveryTokenHasOneOwner(SourceText source, SyntaxNode root)
    {
        var held = new List<(Token Token, SyntaxNode Owner)>();
        Collect(root, root, held, new HashSet<SyntaxNode>(ReferenceEqualityComparer.Instance));

        var failures = new List<string>();
        foreach (var token in new Silk.Compiler.Lexer.Lexer(source).Tokenize())
        {
            if (token.Kind == TokenKind.EndOfFile || token.Span.Length == 0)
                continue;

            // A node may hold one token for several the lexer read, such as a whole string.
            var owners = held
                .Where(entry => entry.Token.Span.Length > 0
                    && entry.Token.Span.Start <= token.Span.Start && token.Span.End <= entry.Token.Span.End)
                .Select(entry => entry.Owner.GetType().Name)
                .ToList();
            if (owners.Count != 1)
                failures.Add($"{token.Kind} at {source.GetLineAndColumn(token.Span.Start)} is held by [{string.Join(", ", owners)}].");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static void Collect(object? value, SyntaxNode owner, List<(Token, SyntaxNode)> held, HashSet<SyntaxNode> visited)
    {
        switch (value)
        {
            case null or string:
                return;
            case Token token:
                held.Add((token, owner));
                return;
            case SyntaxNode node:
                if (visited.Add(node))
                    CollectFields(node, node, held, visited);
                return;
            case IEnumerable items when value.GetType().Namespace?.StartsWith("Silk.Compiler", StringComparison.Ordinal) != true:
                if (IsDefaultImmutableArray(value))
                    return;
                foreach (var item in items)
                    Collect(item, owner, held, visited);
                return;
            default:
                // A value that groups a node's tokens and nodes, such as a separated list.
                if (value.GetType().Namespace?.StartsWith("Silk.Compiler.Syntax", StringComparison.Ordinal) == true
                    && !value.GetType().IsEnum)
                    CollectFields(value, owner, held, visited);
                return;
        }
    }

    private static bool IsDefaultImmutableArray(object value)
        => value.GetType() is { IsGenericType: true } type
            && type.GetGenericTypeDefinition() == typeof(ImmutableArray<>)
            && (bool)type.GetProperty(nameof(ImmutableArray<int>.IsDefault))!.GetValue(value)!;

    private static void CollectFields(object value, SyntaxNode owner, List<(Token, SyntaxNode)> held, HashSet<SyntaxNode> visited)
    {
        for (var type = value.GetType(); type is not null && type != typeof(object); type = type.BaseType)
        {
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Collect(field.GetValue(value), owner, held, visited);
        }
    }
}
