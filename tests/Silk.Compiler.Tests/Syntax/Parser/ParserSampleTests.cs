using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Parses the sample programs under <c>Samples/</c>. Samples use parts of the language the
/// compiler cannot bind yet, so they are only parsed; a sample moves to the integration
/// fixtures, which are all run, once its vertical lands. Samples under <c>malformed/</c>
/// must fail to parse with the error each pins, and every other sample must parse cleanly.
/// </summary>
public sealed class ParserSampleTests
{
    private const string MalformedDirectory = "malformed";

    private static readonly string SamplesDirectory = Path.Combine(AppContext.BaseDirectory, "Syntax", "Parser", "Samples");

    /// <summary>
    /// The first error each malformed sample reports: its line, column and message.
    /// </summary>
    public static TheoryData<string, int, int, string> MalformedSamples { get; } = new()
    {
        { "bad-expression.silk", 8, 5, "Unexpected 'let'" },
        { "missing-brace.silk", 10, 1, "Expected '}', got end of file" },
        { "multiple-errors.silk", 4, 11, "Expected ':' after parameter name" },
    };

    public static TheoryData<string> ValidSamples()
    {
        var samples = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(SamplesDirectory, "*.silk", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var relativePath = Path.GetRelativePath(SamplesDirectory, file).Replace('\\', '/');
            if (!relativePath.StartsWith($"{MalformedDirectory}/", StringComparison.Ordinal))
                samples.Add(relativePath);
        }

        return samples;
    }

    [Theory]
    [MemberData(nameof(ValidSamples))]
    public void ValidSample_ParsesWithoutDiagnostics(string relativePath)
    {
        var (_, diagnostics) = Parse(relativePath);

        Assert.Empty(diagnostics);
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

    [Fact]
    public void EveryMalformedSample_PinsItsFirstError()
    {
        var onDisk = Directory.GetFiles(Path.Combine(SamplesDirectory, MalformedDirectory), "*.silk", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(Path.Combine(SamplesDirectory, MalformedDirectory), file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);

        Assert.Equal(MalformedSamples.Select(row => (string)row[0]).Order(StringComparer.Ordinal), onDisk);
    }

    private static (SourceText Source, IReadOnlyList<Diagnostic> Diagnostics) Parse(string relativePath)
    {
        var source = SourceText.From(File.ReadAllText(Path.Combine(SamplesDirectory, relativePath)));
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(source));

        parser.Parse();

        return (source, [.. parser.Diagnostics]);
    }
}
