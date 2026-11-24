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
    /// A node holds the tokens it stores in its fields, directly or in a list. A node may
    /// hold one token for several the lexer read, such as a whole string, and the parser
    /// may split one token the lexer read into parts that different nodes hold, such as
    /// the <c>?</c> and <c>.</c> of <c>?.</c> in a function type's nullable receiver.
    /// </summary>
    public static void AssertEveryTokenHasOneOwner(SourceText source, SyntaxNode root)
    {
        var held = new List<(Token Token, SyntaxNode Owner)>();
        Collect(root, root, held, new HashSet<SyntaxNode>(ReferenceEqualityComparer.Instance));
        held.RemoveAll(entry => entry.Token.Span.Length == 0);

        var failures = new List<string>();
        foreach (var token in new Silk.Compiler.Lexer.Lexer(source).Tokenize())
        {
            if (token.Kind == TokenKind.EndOfFile || token.Span.Length == 0)
                continue;

            var containing = held.Where(entry => entry.Token.Span.Start <= token.Span.Start && token.Span.End <= entry.Token.Span.End).ToList();
            var parts = containing.Count == 0
                ? held.Where(entry => token.Span.Start <= entry.Token.Span.Start && entry.Token.Span.End <= token.Span.End)
                    .OrderBy(entry => entry.Token.Span.Start)
                    .ToList()
                : [];
            if (containing.Count != 1 && !Tiles(token, parts))
            {
                var owners = containing.Count > 0 ? containing : parts;
                failures.Add($"{token.Kind} at {source.GetLineAndColumn(token.Span.Start)} is held by [{string.Join(", ", owners.Select(entry => entry.Owner.GetType().Name))}].");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    /// <summary>
    /// Whether <paramref name="parts"/>, ordered by start, cover <paramref name="token"/>
    /// end to end without overlapping, so each of its characters is held exactly once.
    /// </summary>
    private static bool Tiles(Token token, List<(Token Token, SyntaxNode Owner)> parts)
    {
        if (parts.Count == 0)
            return false;

        var next = token.Span.Start;
        foreach (var (part, _) in parts)
        {
            if (part.Span.Start != next)
                return false;
            next = part.Span.End;
        }

        return next == token.Span.End;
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
