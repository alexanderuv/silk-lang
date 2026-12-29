using Silk.Compiler;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;

namespace Silk.Integration.Tests;

/// <summary>
/// Guards that a mistake gives one error, and none about what follows from it: misspells names where the fixtures that run
/// use them, one at a time.
/// </summary>
public sealed class MisspelledNameTests
{
    /// <summary>
    /// The misspelled names that give more than the error about the name. Nothing may be added.
    /// </summary>
    private static readonly string[] Exceptions =
    [
        // The name is in a test for null. Without the test, what it would have proved is an error where it is used.
        "smart-casts-assertions.silk: 'City' has errors: 2, at the name: 1",
    ];

    [Fact]
    public void MisspelledName_GivesOneError()
    {
        var found = CompilationTests.RunningFixtures
            .Select(static row => (string)row[0])
            .AsParallel()
            .SelectMany(MisspellNamesIn)
            .Where(static misspelled => misspelled is not { Errors: 1, AtName: 1 })
            .Select(static misspelled => $"{misspelled.Fixture}: '{misspelled.Name}' has errors: {misspelled.Errors}, at the name: {misspelled.AtName}")
            .ToList();

        var added = found.Except(Exceptions).ToList();
        Assert.True(added.Count == 0, $"A misspelled name has to give one error, at the name, so report nothing that follows from it: {string.Join("; ", added)}.");
        var gone = Exceptions.Except(found).ToList();
        Assert.True(gone.Count == 0, $"These exceptions are no longer needed, so delete them from {nameof(Exceptions)}: {string.Join("; ", gone)}.");
    }

    /// <summary>
    /// Compiles <paramref name="fixture"/> once for each kind of name, with one misspelled: the names of variables and functions,
    /// those of members, and those of types. It is the first use of the name that comes first in the alphabet, which hardly ever
    /// changes when the fixture does.
    /// </summary>
    private static IEnumerable<(string Fixture, string Name, int Errors, int AtName)> MisspellNamesIn(string fixture)
    {
        var source = CompilationTests.ReadFixture(fixture);
        var nodes = Descendants(new Silk.Compiler.Syntax.Parser(new Lexer(SourceText.From(source))).Parse()).ToList();
        IEnumerable<Token>[] kinds =
        [
            nodes.OfType<IdentifierExpression>().Select(static name => name.Identifier),
            nodes.OfType<MemberExpression>().Select(static member => member.MemberName),
            nodes.OfType<SimpleTypeSyntax>().Select(static type => type.Name),
        ];

        foreach (var names in kinds.Where(static names => names.Any()))
        {
            var name = names
                .Select(static name => name.Span)
                .OrderBy(name => source[name.Start..name.End], StringComparer.Ordinal)
                .ThenBy(static name => name.Start)
                .First();
            var errors = ErrorsOf(source.Insert(name.End - 1, "x"));
            var misspelled = TextSpan.FromBounds(name.Start, name.End + 1);
            yield return (fixture, source[name.Start..name.End], errors.Count, errors.Count(error => error.Span.Contains(misspelled)));
        }
    }

    private static List<Diagnostic> ErrorsOf(string source)
        => [.. new Compilation(SourceText.From(source), "program")
            .Compile(new InMemoryAssemblyOutput())
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode node) => node.Children.SelectMany(Descendants).Prepend(node);
}
