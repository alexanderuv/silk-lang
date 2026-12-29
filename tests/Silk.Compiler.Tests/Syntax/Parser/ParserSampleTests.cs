using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Parses the sample programs under <c>Samples/</c>. Samples do not bind: some use parts of
/// the language the compiler does not support yet, others use undeclared names or break a
/// language rule. So they are only parsed and are not feature coverage; the integration
/// fixtures, which all run or fail with pinned diagnostics, are. Samples under
/// <c>malformed/</c> must fail to parse with the error each pins, and every other sample
/// must parse cleanly.
/// </summary>
public sealed class ParserSampleTests
{
    private const string MalformedDirectory = "malformed";

    private static readonly string SamplesDirectory = Path.Combine(AppContext.BaseDirectory, "Syntax", "Parser", "Samples");

    private static readonly string MalformedSamplesDirectory = Path.Combine(SamplesDirectory, MalformedDirectory);

    /// <summary>
    /// The first error each malformed sample reports: its line, column and message.
    /// </summary>
    public static TheoryData<string, int, int, string> MalformedSamples { get; } = new()
    {
        { "bad-expression.silk", 8, 5, "Expected expression, got 'let'" },
        { "dangling-operator.silk", 5, 5, "Expected expression, got ')'" },
        { "missing-brace.silk", 10, 1, "Expected '}', got end of file" },
        { "multiple-errors.silk", 4, 11, "Expected ':' after parameter name, got ')'" },
    };

    /// <summary>
    /// The file name of each malformed sample.
    /// </summary>
    public static TheoryData<string> MalformedSampleFiles { get; } = new(MalformedSamples.Select(row => (string)row[0]));

    /// <summary>
    /// Every sample outside <c>malformed/</c>, as a path relative to <c>Samples/</c>.
    /// </summary>
    public static TheoryData<string> ValidSamples { get; } = new(
        SilkFilesUnder(SamplesDirectory).Where(path => !path.StartsWith($"{MalformedDirectory}/", StringComparison.Ordinal)));

    [Theory]
    [MemberData(nameof(ValidSamples))]
    public void ValidSample_ParsesWithoutDiagnostics(string relativePath)
    {
        var (_, _, diagnostics) = Parse(relativePath);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [MemberData(nameof(ValidSamples))]
    public void ValidSample_HasEveryNodesChildrenInSourceOrder(string relativePath)
    {
        var (_, unit, _) = Parse(relativePath);

        Assert.All(Descendants(unit), node =>
        {
            var starts = node.Children.Select(child => child.Span.Start).ToList();
            Assert.True(starts.SequenceEqual(starts.Order()), $"The children of the {node.Description} at {node.Span} are out of source order.");
        });
    }

    [Theory]
    [MemberData(nameof(ValidSamples))]
    public void ValidSample_GivesEveryTokenOneOwner(string relativePath)
    {
        var (source, unit, _) = Parse(relativePath);

        TokenOwnership.AssertEveryTokenHasOneOwner(source, unit);
    }

    [Theory]
    [MemberData(nameof(MalformedSamples))]
    public void MalformedSample_ReportsItsFirstError(string fileName, int line, int column, string message)
    {
        var (source, _, diagnostics) = Parse($"{MalformedDirectory}/{fileName}");

        Assert.NotEmpty(diagnostics);
        var first = diagnostics[0];
        Assert.Equal(DiagnosticSeverity.Error, first.Severity);
        Assert.Equal(((line, column), message), (source.GetLineAndColumn(first.Span.Start), first.Message));
    }

    /// <summary>
    /// Each error abandons one statement or declaration, which becomes one error node: the
    /// diagnostics pair off with the error nodes in order, each at or after its node's start
    /// and not after the next node's, which may start at the token that ends the construct and
    /// that its error is reported at; no abandoned statement holds a <c>}</c> it did not open, so a block's
    /// <c>}</c> stays with the block; and every token still has exactly one owner.
    /// </summary>
    [Theory]
    [MemberData(nameof(MalformedSampleFiles))]
    public void MalformedSample_ReportsOneErrorPerAbandonedConstruct(string fileName)
    {
        var source = SourceText.From(File.ReadAllText(Path.Combine(MalformedSamplesDirectory, fileName)));
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(source));

        var unit = parser.Parse();

        var errorSpans = Descendants(unit)
            .Select(node => node switch { ErrorExpression or ErrorNode => node.Span, _ => (TextSpan?)null })
            .OfType<TextSpan>()
            .ToList();
        Assert.Equal(errorSpans.Count, parser.Diagnostics.Count);
        var nextStarts = errorSpans.Skip(1).Select(span => span.Start).Append(source.Length);
        Assert.All(parser.Diagnostics.Zip(errorSpans, nextStarts), error =>
            Assert.InRange(error.First.Span.Start, error.Second.Start, error.Third));
        Assert.All(Descendants(unit).OfType<ErrorExpression>(), statement =>
            Assert.True(ClosesOnlyBracesItOpens(statement.SkippedTokens), $"The statement at {statement.Span} holds a '}}' it did not open."));
        TokenOwnership.AssertEveryTokenHasOneOwner(source, unit);
    }

    private static bool ClosesOnlyBracesItOpens(IEnumerable<Silk.Compiler.Lexer.Token> tokens)
    {
        var depth = 0;
        foreach (var token in tokens)
        {
            depth += token.Kind switch
            {
                Silk.Compiler.Lexer.TokenKind.OpenBrace => 1,
                Silk.Compiler.Lexer.TokenKind.CloseBrace => -1,
                _ => 0,
            };
            if (depth < 0)
                return false;
        }

        return true;
    }

    private static IEnumerable<SyntaxNode> Descendants(SyntaxNode node)
        => node.Children.SelectMany(Descendants).Prepend(node);

    [Fact]
    public void EveryMalformedSample_PinsItsFirstError()
    {
        Assert.Equal(MalformedSamples.Select(row => (string)row[0]).Order(StringComparer.Ordinal), SilkFilesUnder(MalformedSamplesDirectory));
    }

    private static IEnumerable<string> SilkFilesUnder(string directory)
        => Directory.GetFiles(directory, "*.silk", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(directory, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);

    private static (SourceText Source, CompilationUnit Unit, IReadOnlyList<Diagnostic> Diagnostics) Parse(string relativePath)
    {
        var source = SourceText.From(File.ReadAllText(Path.Combine(SamplesDirectory, relativePath)));
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(source));

        var unit = parser.Parse();

        return (source, unit, [.. parser.Diagnostics]);
    }
}
