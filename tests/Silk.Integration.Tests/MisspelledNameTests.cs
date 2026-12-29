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
    /// The misspelled names that give more errors than the one about the name. Nothing may be added.
    /// </summary>
    private static readonly string[] Exceptions =
    [
        // The name is in a test for null or for a type. Without the test, what it would have proved is an error where it is used.
        "smart-casts-assertions.silk: 2 errors for 'City'",
        "smart-casts-exceptions.silk: 2 errors for 'e'",
    ];

    [Fact]
    public void MisspelledName_GivesOneError()
    {
        var found = CompilationTests.RunningFixtures
            .Select(static row => (string)row[0])
            .AsParallel()
            .SelectMany(MisspellNamesIn)
            .Where(static misspelled => misspelled.Errors != 1)
            .Select(static misspelled => $"{misspelled.Fixture}: {misspelled.Errors} errors for '{misspelled.Name}'")
            .ToList();

        var added = found.Except(Exceptions).ToList();
        Assert.True(added.Count == 0, $"A misspelled name has to give one error, so report nothing that follows from it: {string.Join(", ", added)}.");
        var gone = Exceptions.Except(found).ToList();
        Assert.True(gone.Count == 0, $"These exceptions are no longer needed, so delete them from {nameof(Exceptions)}: {string.Join(", ", gone)}.");
    }

    /// <summary>
    /// Compiles <paramref name="fixture"/> once with each name misspelled that is in the middle of those of its kind: the names of
    /// variables and functions, those of members, and those of types.
    /// </summary>
    private static IEnumerable<(string Fixture, string Name, int Errors)> MisspellNamesIn(string fixture)
    {
        var source = CompilationTests.ReadFixture(fixture);
        var nodes = Descendants(new Silk.Compiler.Syntax.Parser(new Lexer(SourceText.From(source))).Parse()).ToList();
        Token[][] kinds =
        [
            [.. nodes.OfType<IdentifierExpression>().Select(static name => name.Identifier)],
            [.. nodes.OfType<MemberExpression>().Select(static member => member.MemberName)],
            [.. nodes.OfType<SimpleTypeSyntax>().Select(static type => type.Name)],
        ];

        return kinds
            .Where(static names => names.Length > 0)
            .Select(static names => names[names.Length / 2].Span)
            .Select(name => (fixture, source[name.Start..name.End], CountErrors(source.Insert(name.End - 1, "x"))));
    }

    private static int CountErrors(string source)
        => new Compilation(SourceText.From(source), "program")
            .Compile(new InMemoryAssemblyOutput())
            .Count(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode node) => node.Children.SelectMany(Descendants).Prepend(node);
}
