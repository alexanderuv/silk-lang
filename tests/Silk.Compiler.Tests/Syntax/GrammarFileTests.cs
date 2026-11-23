using System.Text;

namespace Silk.Compiler.Tests.Syntax;

/// <summary>
/// Checks the authoritative grammar, <c>grammar/silk.ebnf</c>, for consistency with itself.
/// </summary>
public sealed class GrammarFileTests
{
    private static readonly Lazy<IReadOnlyList<Rule>> Rules = new(() => ReadRules(File.ReadAllText(GrammarPath())));

    [Fact]
    public void Grammar_EveryNameItUsesIsDefined()
    {
        var defined = Rules.Value.Select(rule => rule.Name).ToHashSet(StringComparer.Ordinal);

        var undefined = Rules.Value
            .SelectMany(rule => rule.Uses.Where(name => !defined.Contains(name)).Select(name => $"{name} (in {rule.Name})"))
            .Distinct()
            .ToList();

        Assert.True(undefined.Count == 0, $"Used but not defined: {string.Join(", ", undefined)}");
    }

    [Fact]
    public void Grammar_DefinesEachNameOnce()
    {
        var duplicates = Rules.Value
            .GroupBy(rule => rule.Name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();

        Assert.Empty(duplicates);
    }

    [Fact]
    public void Grammar_ReadsAsRules()
    {
        // Guards the reader the other tests rely on: a grammar that read as nothing
        // would pass them trivially.
        Assert.Contains(Rules.Value, rule => rule.Name == "compilationUnit");
        Assert.Contains(Rules.Value, rule => rule.Name == "loopStatement" && rule.Uses.Contains("forStatement"));
    }

    /// <summary>A rule of the grammar: its name and the names its definition uses.</summary>
    private sealed record Rule(string Name, IReadOnlyList<string> Uses);

    private static string GrammarPath()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Silk.slnx")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return Path.Combine(dir, "grammar", "silk.ebnf");
    }

    /// <summary>
    /// Reads <c>name = definition ;</c> rules, skipping (possibly nested) comments and
    /// terminal strings. Fails the test on text that is not a sequence of rules.
    /// </summary>
    private static List<Rule> ReadRules(string grammar)
    {
        var rules = new List<Rule>();
        string? name = null;
        List<string>? uses = null;

        foreach (var token in Tokenize(grammar))
        {
            if (name is null)
            {
                Assert.True(IsName(token), $"Expected a rule name, got '{token}'.");
                name = token;
            }
            else if (uses is null)
            {
                Assert.True(token == "=", $"Expected '=' after rule name '{name}', got '{token}'.");
                uses = [];
            }
            else if (token == ";")
            {
                rules.Add(new Rule(name, uses));
                (name, uses) = (null, null);
            }
            else if (IsName(token))
            {
                uses.Add(token);
            }
        }

        Assert.True(name is null, $"Rule '{name}' has no closing ';'.");
        return rules;
    }

    private static bool IsName(string token) => char.IsAsciiLetter(token[0]);

    /// <summary>
    /// Splits <paramref name="grammar"/> into names and symbols. Comments and terminal
    /// strings are dropped; each terminal string leaves a <c>"</c> in its place.
    /// </summary>
    private static IEnumerable<string> Tokenize(string grammar)
    {
        var i = 0;
        while (i < grammar.Length)
        {
            var c = grammar[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '(' && At(grammar, i + 1, '*'))
            {
                i = SkipComment(grammar, i);
            }
            else if (c is '"' or '\'')
            {
                var close = grammar.IndexOf(c, i + 1);
                Assert.True(close > i, $"Unterminated terminal string at offset {i}.");
                i = close + 1;
                yield return "\"";
            }
            else if (char.IsAsciiLetter(c))
            {
                var name = new StringBuilder();
                while (i < grammar.Length && (char.IsAsciiLetterOrDigit(grammar[i]) || grammar[i] == '_'))
                    name.Append(grammar[i++]);
                yield return name.ToString();
            }
            else
            {
                i++;
                yield return c.ToString();
            }
        }
    }

    /// <summary>Returns the offset just past the comment that opens at <paramref name="start"/>.</summary>
    private static int SkipComment(string grammar, int start)
    {
        var depth = 0;
        var i = start;
        while (i < grammar.Length)
        {
            if (grammar[i] == '(' && At(grammar, i + 1, '*'))
            {
                depth++;
                i += 2;
            }
            else if (grammar[i] == '*' && At(grammar, i + 1, ')'))
            {
                depth--;
                i += 2;
                if (depth == 0)
                    return i;
            }
            else
            {
                i++;
            }
        }

        Assert.Fail($"Unterminated comment at offset {start}.");
        return i;
    }

    private static bool At(string text, int index, char expected) => index < text.Length && text[index] == expected;
}
