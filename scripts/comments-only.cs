#!/usr/bin/env dotnet
#:package Microsoft.CodeAnalysis.CSharp@5.0.0
#:property PublishAot=false

// Proves that a change to 'src/' only changes comments and white space: the C# parser reads every changed file before and
// after, and both must have the same tokens and preprocessor directives in the same order.
//
// usage: dotnet run scripts/comments-only.cs -- <base> [<head>]

using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

if (args.Length is not (1 or 2))
{
    Console.Error.WriteLine("usage: dotnet run scripts/comments-only.cs -- <base> [<head>]");
    return 2;
}

var head = Git("rev-parse", args.ElementAtOrDefault(1) ?? "HEAD").Trim();
var @base = Git("merge-base", args[0], head).Trim();
var differences = new List<string>();
var (files, linesBefore, linesAfter) = (0, 0, 0);

// Each line is ':<old mode> <new mode> <old blob> <new blob> <status>', a tab and the path.
foreach (var line in Git("diff", "--raw", "--no-renames", "--no-abbrev", @base, head).Split('\n', StringSplitOptions.RemoveEmptyEntries))
{
    var (change, path) = (line.Split('\t')[0].TrimStart(':').Split(' '), line.Split('\t')[1]);
    // Git puts a path with unusual characters in quotes. Such a file is not compared, so it counts as a difference.
    if (!path.TrimStart('"').StartsWith("src/", StringComparison.Ordinal))
    {
        Console.WriteLine($"not checked, because it is outside src/: {path}");
    }
    else if (change[4] != "M" || change[0] != change[1] || !path.EndsWith(".cs", StringComparison.Ordinal))
    {
        differences.Add($"{path}: is new, gone, not C#, or has another mode");
    }
    else
    {
        var (before, after) = (Parse(Git("cat-file", "blob", change[2])), Parse(Git("cat-file", "blob", change[3])));
        if (!ReadCode(before).SequenceEqual(ReadCode(after)))
        {
            differences.Add($"{path}: the code changed");
        }

        files++;
        linesBefore += CountCommentLines(before);
        linesAfter += CountCommentLines(after);
    }
}

if (files == 0 || differences.Count > 0)
{
    Console.WriteLine(string.Join('\n', differences));
    Console.WriteLine($"NOT PROVEN to change only comments: {files} files compared, {differences.Count} differences");
    return 1;
}

Console.WriteLine($"COMMENTS ONLY: {files} files, {linesBefore} lines with comments before and {linesAfter} after, {@base}..{head}");
return 0;

// Without a documentation mode, the parser treats documentation like any other comment.
static SyntaxNode Parse(string text)
    => CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.None)).GetRoot();

static IEnumerable<(SyntaxKind Kind, string Text)> ReadCode(SyntaxNode root)
{
    foreach (var token in root.DescendantTokens(descendIntoTrivia: true))
    {
        foreach (var trivia in token.LeadingTrivia.Where(IsCode))
        {
            yield return (trivia.Kind(), trivia.ToString());
        }

        yield return (token.Kind(), token.Text);
    }
}

// Code that '#if' leaves out, and the text after '#region' or '#error', are not tokens.
static bool IsCode(SyntaxTrivia trivia)
    => trivia.Kind() is SyntaxKind.DisabledTextTrivia or SyntaxKind.PreprocessingMessageTrivia;

static int CountCommentLines(SyntaxNode root)
{
    var text = root.GetText();
    return root.DescendantTrivia()
        .Where(trivia => trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia)
        .SelectMany(trivia =>
        {
            LinePositionSpan lines = text.Lines.GetLinePositionSpan(trivia.Span);
            return Enumerable.Range(lines.Start.Line, lines.End.Line - lines.Start.Line + 1);
        })
        .Distinct()
        .Count();
}

static string Git(params string[] arguments)
{
    using var process = Process.Start(new ProcessStartInfo("git", arguments) { RedirectStandardOutput = true })!;
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return process.ExitCode == 0 ? output : throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed");
}
