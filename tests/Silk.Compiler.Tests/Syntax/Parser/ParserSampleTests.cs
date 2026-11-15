using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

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
        { "bad-expression.silk", 5, 16, "Expected expression, got 'let'" },
        { "missing-brace.silk", 9, 2, "Expected '}', got end of file" },
        { "multiple-errors.silk", 4, 11, "Expected ':' after parameter name" },
    };

    /// <summary>
    /// The file name of every malformed sample.
    /// </summary>
    public static TheoryData<string> MalformedSampleFiles { get; } = new(SilkFilesUnder(MalformedSamplesDirectory));

    /// <summary>
    /// Every sample outside <c>malformed/</c>, as a path relative to <c>Samples/</c>.
    /// </summary>
    public static TheoryData<string> ValidSamples { get; } = new(
        SilkFilesUnder(SamplesDirectory).Where(path => !path.StartsWith($"{MalformedDirectory}/", StringComparison.Ordinal)));

    [Theory]
    [MemberData(nameof(ValidSamples))]
    public void ValidSample_ParsesWithoutDiagnostics(string relativePath)
    {
        var (_, diagnostics) = Parse(relativePath);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [MemberData(nameof(ValidSamples))]
    public void ValidSample_GivesEveryTokenOneOwner(string relativePath)
    {
        var text = File.ReadAllText(Path.Combine(SamplesDirectory, relativePath));
        var unit = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(text))).Parse();

        RecoveryRules.AssertEveryTokenHasOneOwner(text, unit);
    }

    [Theory]
    [MemberData(nameof(MalformedSamples))]
    public void MalformedSample_ReportsItsFirstError(string fileName, int line, int column, string message)
    {
        var (source, diagnostics) = Parse($"{MalformedDirectory}/{fileName}");

        Assert.NotEmpty(diagnostics);
        var first = diagnostics[0];
        Assert.Equal(DiagnosticSeverity.Error, first.Severity);
        Assert.Equal(((line, column), message), (source.GetLineAndColumn(first.Span.Start), first.Message));
    }

    [Theory]
    [MemberData(nameof(MalformedSampleFiles))]
    public void MalformedSample_KeepsTheRecoveryRules(string fileName)
    {
        var text = File.ReadAllText(Path.Combine(MalformedSamplesDirectory, fileName));
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(text)));
        var unit = parser.Parse();

        RecoveryRules.AssertEveryTokenHasOneOwner(text, unit);
        RecoveryRules.AssertMissingTokensAreZeroWidthAndReported(text, unit, parser.Diagnostics);
        RecoveryRules.AssertOneDiagnosticPerToken(text, parser.Diagnostics);
    }

    [Fact]
    public void EveryMalformedSample_PinsItsFirstError()
    {
        Assert.Equal(MalformedSamples.Select(row => (string)row[0]).Order(StringComparer.Ordinal), SilkFilesUnder(MalformedSamplesDirectory));
    }

    private static IEnumerable<string> SilkFilesUnder(string directory)
        => Directory.GetFiles(directory, "*.silk", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(directory, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);

    private static (SourceText Source, IReadOnlyList<Diagnostic> Diagnostics) Parse(string relativePath)
    {
        var source = SourceText.From(File.ReadAllText(Path.Combine(SamplesDirectory, relativePath)));
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(source));

        parser.Parse();

        return (source, [.. parser.Diagnostics]);
    }
}
