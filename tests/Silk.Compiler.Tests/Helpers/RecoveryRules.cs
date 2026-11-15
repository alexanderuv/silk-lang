using System.Collections;
using System.Reflection;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Helpers;

/// <summary>
/// Checks the parser's recovery rules on a parsed file: every source token has one owner,
/// every stored node is a child of the node that holds it, closers belong to their
/// openers, missing tokens are zero-width and reported, and no two diagnostics share a
/// token.
/// </summary>
internal static class RecoveryRules
{
    /// <summary>
    /// Parses <paramref name="source"/>, asserts that the tree and diagnostics obey the
    /// recovery rules, and returns them.
    /// </summary>
    public static (CompilationUnit Unit, IReadOnlyList<Diagnostic> Diagnostics) ParseObeyingRules(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();
        IReadOnlyList<Diagnostic> diagnostics = [.. parser.Diagnostics];

        AssertEveryTokenHasOneOwner(source, unit);
        AssertEveryNodeIsAChild(unit);
        AssertClosersBelongToTheirOpeners(source, unit);
        AssertMissingTokensAreZeroWidthAndReported(source, unit, diagnostics);
        AssertOneDiagnosticPerToken(source, diagnostics);
        return (unit, diagnostics);
    }

    /// <summary>
    /// Asserts that every character of every token the lexer reads from
    /// <paramref name="source"/> belongs to exactly one token held by
    /// <paramref name="unit"/>: no token is dropped or held twice. A token the parser merges
    /// with its neighbours, such as a string's quotes and content, or splits, such as
    /// <c>?.</c> read as <c>?</c> then <c>.</c>, is owned through the tokens it became. A
    /// zero-width token, such as the <c>StringEnd</c> that closes an unterminated string,
    /// covers no character, so it is held once: as itself, or as the end of the one token a
    /// non-interpolated string is merged into, which runs from its opening quote to it.
    /// </summary>
    private static void AssertEveryTokenHasOneOwner(string source, CompilationUnit unit)
    {
        var owned = TokensOf(unit).Where(t => !t.IsMissing).ToList();
        var sourceTokens = SourceTokens(source);
        var stringStarts = sourceTokens.Where(t => t.Kind == TokenKind.StringStart).Select(t => t.Span.Start).ToHashSet();
        foreach (var token in sourceTokens)
        {
            if (token.Span.Length == 0 && token.Kind != TokenKind.EndOfFile)
            {
                var holders = owned.Count(o => o.Kind == token.Kind && o.Span == token.Span
                    || o.Kind == TokenKind.StringContent && stringStarts.Contains(o.Span.Start) && o.Span.End == token.Span.Start);
                Assert.True(holders == 1,
                    $"Zero-width {token.Kind} at {token.Span.Start} is held {holders} times in:\n{source}");
            }

            for (var position = token.Span.Start; position < token.Span.End; position++)
            {
                var owners = owned.Count(o => o.Span.Start <= position && position < o.Span.End);
                Assert.True(owners == 1,
                    $"{token.Kind} at {token.Span.Start} has {owners} owners in:\n{source}");
            }
        }
    }

    /// <summary>
    /// Asserts that closers belong to their openers. A closer pairs with the innermost open
    /// opener of its kind, closing the openers inside it; a closer with no open opener of
    /// its kind pairs with nothing and must be skipped. A paired closer is held by the node
    /// that holds its opener, or skipped with it. A string or an interpolation is a closed
    /// world: a closer inside one pairs only with an opener inside it.
    /// </summary>
    private static void AssertClosersBelongToTheirOpeners(string source, CompilationUnit unit)
    {
        // A string with no interpolation is one merged token, so a delimiter's owner is the
        // node holding the token that covers it.
        var owned = NodesOf(unit)
            .SelectMany(node => DirectTokensOf(node).Where(t => !t.IsMissing && t.Span.Length > 0).Select(t => (t.Span, node)))
            .ToList();
        SyntaxNode OwnerOf(Token token) => owned.First(o => o.Span.Start <= token.Span.Start && token.Span.Start < o.Span.End).node;

        var open = new List<Token>();
        foreach (var token in SourceTokens(source))
        {
            if (CloserOf(token.Kind) is not null)
            {
                open.Add(token);
                continue;
            }

            if (!IsCloser(token.Kind))
                continue;

            var world = open.FindLastIndex(opener => opener.Kind is TokenKind.StringStart or TokenKind.InterpolationStart);
            var at = open.FindLastIndex(opener => CloserOf(opener.Kind) == token.Kind);
            if (token.Span.Length == 0)
            {
                // A zero-width closer the lexer supplied for an unterminated string covers no
                // character; the ownership check, not this one, checks who holds it.
                if (at >= 0 && at >= world)
                    open.RemoveRange(at, open.Count - at);
                continue;
            }

            var closerOwner = OwnerOf(token);
            if (at < 0 || at < world)
            {
                Assert.True(IsError(closerOwner),
                    $"The {token.Kind} at {token.Span.Start} closes nothing but is held by {closerOwner.GetType().Name}, in:\n{source}");
                continue;
            }

            var opener = open[at];
            open.RemoveRange(at, open.Count - at);
            var openerOwner = OwnerOf(opener);
            Assert.True(ReferenceEquals(openerOwner, closerOwner),
                $"{closerOwner.GetType().Name} holds the {token.Kind} at {token.Span.Start}, which closes the opener at {opener.Span.Start} held by {openerOwner.GetType().Name}, in:\n{source}");
        }
    }

    private static bool IsError(SyntaxNode node) =>
        node is ErrorNode or ErrorExpression;

    private static bool IsCloser(TokenKind kind) =>
        kind is TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.CloseBrace
            or TokenKind.StringEnd or TokenKind.InterpolationEnd;

    private static TokenKind? CloserOf(TokenKind opener) => opener switch
    {
        TokenKind.OpenParen => TokenKind.CloseParen,
        TokenKind.OpenBracket or TokenKind.QuestionOpenBracket => TokenKind.CloseBracket,
        TokenKind.OpenBrace => TokenKind.CloseBrace,
        TokenKind.StringStart => TokenKind.StringEnd,
        TokenKind.InterpolationStart => TokenKind.InterpolationEnd,
        _ => null,
    };

    /// <summary>
    /// Asserts that every missing token in <paramref name="unit"/> is zero-width at the end
    /// of a source token, and that a diagnostic belongs to the token it is missing before.
    /// </summary>
    private static void AssertMissingTokensAreZeroWidthAndReported(
        string source, CompilationUnit unit, IReadOnlyList<Diagnostic> diagnostics)
    {
        var tokens = SourceTokens(source);
        foreach (var missing in TokensOf(unit).Where(t => t.IsMissing))
        {
            Assert.Equal(0, missing.Span.Length);
            Assert.True(tokens.Any(t => t.Span.End == missing.Span.Start),
                $"Missing {missing.Kind} at {missing.Span.Start} is not at the end of a token in:\n{source}");
            var owner = TokenIndexAt(tokens, missing.Span.Start, zeroWidthTokens: false);
            Assert.True(OwnersOf(source, diagnostics).Contains(owner),
                $"Missing {missing.Kind} at {missing.Span.Start} has no diagnostic in:\n{source}");
        }
    }

    /// <summary>
    /// Asserts that no two <paramref name="diagnostics"/> belong to the same token.
    /// </summary>
    private static void AssertOneDiagnosticPerToken(string source, IReadOnlyList<Diagnostic> diagnostics)
    {
        var positions = OwnersOf(source, diagnostics);
        Assert.True(positions.Count == positions.Distinct().Count(),
            $"Two diagnostics at one token: {string.Join("; ", diagnostics.Select(d => $"{d.Message}@{d.Span.Start}"))} in:\n{source}");
    }

    /// <summary>
    /// Collects every token held by <paramref name="node"/> and its descendants, through the
    /// nodes' stored properties; a computed property only exposes what another holds.
    /// </summary>
    private static List<Token> TokensOf(SyntaxNode node)
    {
        var tokens = new List<Token>();
        Walk(node, tokens.Add, static _ => { });
        return tokens;
    }

    /// <summary>
    /// Asserts that every node stored in a node below <paramref name="unit"/> is one of that
    /// node's own <see cref="SyntaxNode.Children"/>, skipped runs included.
    /// </summary>
    private static void AssertEveryNodeIsAChild(CompilationUnit unit)
    {
        foreach (var node in NodesOf(unit))
        {
            var children = new HashSet<SyntaxNode>(node.Children, ReferenceEqualityComparer.Instance);
            foreach (var held in DirectNodesOf(node))
            {
                Assert.True(children.Contains(held),
                    $"{held.GetType().Name} at {held.Span.Start} is held by {node.GetType().Name} but is not one of its children.");
            }
        }
    }

    /// <summary>
    /// The nodes <paramref name="node"/> holds itself, in its stored properties and the lists
    /// they hold, not through a node below it.
    /// </summary>
    private static List<SyntaxNode> DirectNodesOf(SyntaxNode node)
    {
        var nodes = new List<SyntaxNode>();
        foreach (var property in node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (IsStored(property))
                Collect(property.GetValue(node));
        }
        return nodes;

        void Collect(object? value)
        {
            switch (value)
            {
                case SyntaxNode held:
                    nodes.Add(held);
                    break;
                case not null when value.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(SeparatedList<>):
                    Collect(type.GetProperty(nameof(SeparatedList<>.Items))!.GetValue(value));
                    Collect(type.GetProperty(nameof(SeparatedList<>.Skipped))!.GetValue(value));
                    break;
                case IEnumerable items and not string:
                    foreach (var item in items)
                        Collect(item);
                    break;
            }
        }
    }

    /// <summary>
    /// <paramref name="node"/> and every node below it, through the nodes' stored properties.
    /// </summary>
    private static List<SyntaxNode> NodesOf(SyntaxNode node)
    {
        var nodes = new List<SyntaxNode>();
        Walk(node, static _ => { }, nodes.Add);
        return nodes;
    }

    /// <summary>
    /// Visits <paramref name="value"/> and everything stored below it, through the nodes'
    /// stored properties and the lists they hold, calling <paramref name="onToken"/> for each
    /// token and <paramref name="onNode"/> for each node.
    /// </summary>
    private static void Walk(object? value, Action<Token> onToken, Action<SyntaxNode> onNode)
    {
        switch (value)
        {
            case Token token:
                onToken(token);
                break;
            case SyntaxNode node:
                onNode(node);
                foreach (var property in node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (IsStored(property))
                        Walk(property.GetValue(node), onToken, onNode);
                }
                break;
            case not null when value.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(SeparatedList<>):
                Walk(type.GetProperty(nameof(SeparatedList<>.Items))!.GetValue(value), onToken, onNode);
                Walk(type.GetProperty(nameof(SeparatedList<>.Separators))!.GetValue(value), onToken, onNode);
                Walk(type.GetProperty(nameof(SeparatedList<>.Skipped))!.GetValue(value), onToken, onNode);
                break;
            case IEnumerable items and not string:
                foreach (var item in items)
                    Walk(item, onToken, onNode);
                break;
        }
    }

    /// <summary>
    /// The tokens <paramref name="node"/> holds itself, not through a node below it.
    /// </summary>
    private static List<Token> DirectTokensOf(SyntaxNode node)
    {
        var tokens = new List<Token>();
        foreach (var property in node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!IsStored(property))
                continue;
            switch (property.GetValue(node))
            {
                case Token token:
                    tokens.Add(token);
                    break;
                case IEnumerable<Token> many:
                    tokens.AddRange(many);
                    break;
            }
        }
        return tokens;
    }

    private static bool IsStored(PropertyInfo property) =>
        property.DeclaringType!.GetField($"<{property.Name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance) is not null;

    /// <summary>
    /// The tokens <paramref name="diagnostics"/> belong to. A diagnostic belongs to the token
    /// its span starts in, or else the next one with width, so one for a missing token
    /// belongs to the token it is missing before; a lexer diagnostic at a zero-width token
    /// the lexer supplied (an unterminated string's end) belongs to that token.
    /// </summary>
    private static List<int> OwnersOf(string source, IReadOnlyList<Diagnostic> diagnostics)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        List<Token> tokens = [.. lexer.Tokenize()];
        var lexed = lexer.Diagnostics.Select(d => (d.Descriptor, d.Span)).ToHashSet();
        return [.. diagnostics.Select(d => TokenIndexAt(tokens, d.Span.Start, zeroWidthTokens: lexed.Contains((d.Descriptor, d.Span))))];
    }

    private static int TokenIndexAt(List<Token> tokens, int offset, bool zeroWidthTokens) =>
        tokens.FindIndex(t => t.Span.End > offset || zeroWidthTokens && t.Span.Length == 0 && t.Span.Start == offset) is var index and >= 0
            ? index
            : tokens.Count - 1;

    private static List<Token> SourceTokens(string source) =>
        [.. new Silk.Compiler.Lexer.Lexer(SourceText.From(source)).Tokenize()];
}
