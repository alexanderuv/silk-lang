using System.Collections;
using System.Reflection;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Checks the parser's recovery rules on a parsed tree: every source token has one owner,
/// and no two diagnostics are reported at the same token.
/// </summary>
internal static class RecoveryRules
{
    /// <summary>
    /// Asserts that every token the lexer reads from <paramref name="source"/> belongs to exactly
    /// one token of <paramref name="unit"/>: none is dropped or held twice. A token the parser
    /// merges with its neighbours, such as a string's quotes and content, belongs to the merged
    /// token.
    /// </summary>
    public static void AssertEveryTokenHasOneOwner(string source, CompilationUnit unit)
    {
        var owned = TokensOf(unit).Where(t => !t.IsMissing && t.Span.Length > 0).ToList();
        foreach (var token in SourceTokens(source).Where(t => t.Span.Length > 0))
        {
            var owners = owned.Count(o => o.Span.Start <= token.Span.Start && token.Span.End <= o.Span.End);
            Assert.True(owners == 1, $"{token.Kind} at {token.Span.Start} has {owners} owners in {source}");
        }
    }

    /// <summary>
    /// Asserts that no two <paramref name="diagnostics"/> belong to the same token. A diagnostic
    /// belongs to the token of <paramref name="source"/> its span starts in, or else the next
    /// one, so one for a missing token belongs to the token it is missing before.
    /// </summary>
    public static void AssertOneDiagnosticPerToken(string source, IEnumerable<Diagnostic> diagnostics)
    {
        var tokens = SourceTokens(source);
        var positions = diagnostics.Select(d => TokenIndexAt(tokens, d.Span.Start)).ToList();
        Assert.True(positions.Count == positions.Distinct().Count(),
            $"Two diagnostics at one token in {source}: {string.Join("; ", diagnostics.Select(d => $"{d.Message}@{d.Span.Start}"))}");
    }

    /// <summary>
    /// Asserts that every missing token in <paramref name="unit"/> is zero-width at the end of a
    /// source token, or at the start of the file, and that a diagnostic belongs to the token it
    /// is missing before.
    /// </summary>
    public static void AssertMissingTokensAreZeroWidthAndReported(string source, CompilationUnit unit, IEnumerable<Diagnostic> diagnostics)
    {
        var tokens = SourceTokens(source);
        var reported = diagnostics.Select(d => TokenIndexAt(tokens, d.Span.Start)).ToHashSet();
        foreach (var missing in TokensOf(unit).Where(t => t.IsMissing))
        {
            Assert.Equal(0, missing.Span.Length);
            Assert.True(missing.Span.Start == 0 || tokens.Any(t => t.Kind != TokenKind.EndOfFile && t.Span.End == missing.Span.Start),
                $"Missing {missing.Kind} at {missing.Span.Start} is not at the end of a token in {source}");
            Assert.True(reported.Contains(TokenIndexAt(tokens, missing.Span.Start)),
                $"Missing {missing.Kind} at {missing.Span.Start} has no diagnostic in {source}");
        }
    }

    /// <summary>
    /// The token a diagnostic at <paramref name="offset"/> belongs to: the one the offset falls
    /// in, or else the next one.
    /// </summary>
    private static int TokenIndexAt(List<Token> tokens, int offset) =>
        tokens.FindIndex(t => t.Span.End > offset) is var index and >= 0 ? index : tokens.Count - 1;

    private static List<Token> SourceTokens(string source) =>
        [.. new Silk.Compiler.Lexer.Lexer(SourceText.From(source)).Tokenize()];

    /// <summary>
    /// Collects every token held by <paramref name="node"/> and its descendants, through the
    /// nodes' stored public properties; a computed property only exposes what another holds.
    /// A lambda's braces are those of its block body, so they are collected once, from the block.
    /// </summary>
    public static List<Token> TokensOf(SyntaxNode node)
    {
        var tokens = new List<Token>();
        Collect(node);
        return tokens;

        void Collect(object? value)
        {
            switch (value)
            {
                case Token token:
                    tokens.Add(token);
                    break;
                case SyntaxNode child:
                    foreach (var property in child.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (!IsStored(property))
                            continue;
                        if (child is LambdaExpression { Body: Block } && property.Name is nameof(LambdaExpression.OpenBrace) or nameof(LambdaExpression.CloseBrace))
                            continue;
                        Collect(property.GetValue(child));
                    }
                    break;
                case not null when value.GetType().IsGenericType && value.GetType().GetGenericTypeDefinition() == typeof(SeparatedList<>):
                    Collect(value.GetType().GetProperty("Items")!.GetValue(value));
                    Collect(value.GetType().GetProperty("Separators")!.GetValue(value));
                    Collect(value.GetType().GetProperty("Skipped")!.GetValue(value));
                    break;
                case IEnumerable items and not string:
                    foreach (var item in items)
                        Collect(item);
                    break;
            }
        }
    }

    private static bool IsStored(PropertyInfo property) =>
        property.DeclaringType!.GetField($"<{property.Name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance) is not null;
}
