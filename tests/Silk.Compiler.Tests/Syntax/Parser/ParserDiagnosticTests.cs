using System.Reflection;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Each parser error kind has its own descriptor; these tests pin the ID and
/// wording reported for at least one case of every descriptor.
/// </summary>
public class ParserDiagnosticTests
{
    private static Diagnostic SingleParserDiagnostic(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        parser.Parse();
        return Assert.Single(parser.Diagnostics);
    }

    private static Diagnostic FirstParserDiagnostic(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        parser.Parse();
        return parser.Diagnostics.First();
    }

    private static IReadOnlyList<DiagnosticDescriptor> AllDescriptors() =>
        typeof(ParserDiagnostics)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(DiagnosticDescriptor))
            .Select(f => (DiagnosticDescriptor)f.GetValue(null)!)
            .ToList();

    [Fact]
    public void Descriptors_HaveUniqueIdsInParserRange()
    {
        var descriptors = AllDescriptors();
        Assert.NotEmpty(descriptors);
        Assert.Equal(descriptors.Count, descriptors.Select(d => d.Id).Distinct().Count());
        Assert.All(descriptors, d =>
        {
            Assert.StartsWith("SILK", d.Id, StringComparison.Ordinal);
            var number = int.Parse(d.Id["SILK".Length..], System.Globalization.CultureInfo.InvariantCulture);
            Assert.InRange(number, 1001, 1999);
        });
    }

    [Fact]
    public void Descriptors_HaveNoBareMessageFormat()
    {
        Assert.All(AllDescriptors(), d => Assert.NotEqual("{0}", d.MessageFormat.Trim()));
    }

    [Fact]
    public void Descriptors_AreErrors()
    {
        Assert.All(AllDescriptors(), d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
    }

    [Theory]
    // SILK1001 ExpectedToken
    [InlineData("func F(a: Int { }", "SILK1001", "Expected CloseParen, got OpenBrace")]
    // SILK1002 UnexpectedToken: at top level and where an expression is required
    [InlineData("+", "SILK1002", "Unexpected token 'Plus'")]
    [InlineData("func F() = )", "SILK1002", "Unexpected token 'CloseParen'")]
    // SILK1004 ExpectedFunctionTypeArrow
    [InlineData("func F(f: (Int, Int)) { }", "SILK1004", "Expected '->' for function type")]
    // SILK1005 ExpectedArrow
    [InlineData("func F(x: Int) { when (x) { 1 2 } }", "SILK1005", "Expected '->'")]
    // SILK1006 MissingSeparator: statements and when entries
    [InlineData("func F() { Print(1) Print(2) }", "SILK1006", "Consecutive statements on a line must be separated by ';' or a newline")]
    [InlineData("func F(x: Int) { when (x) { 1 -> 2 3 -> 4 } }", "SILK1006", "Consecutive 'when' entries on a line must be separated by ';' or a newline")]
    // SILK1007 ExpectedName
    [InlineData("class { }", "SILK1007", "Expected class name")]
    // SILK1008 ExpectedLabelName
    [InlineData("func F() { return@ }", "SILK1008", "Expected label name after '@'")]
    // SILK1009 ExpectedKeyPathMember
    [InlineData("func F() = \\Foo.", "SILK1009", "Expected member name after '.' in key path")]
    // SILK1013 ExpectedDeclarationAfterModifiers
    [InlineData("public 1", "SILK1013", "Expected declaration after modifiers")]
    // SILK1014 ExpectedMemberDeclaration
    [InlineData("class C { public 1 }", "SILK1014", "Expected member declaration")]
    // SILK1015 ExpectedLoopAfterLabel
    [InlineData("func F() { outer@ if }", "SILK1015", "Expected 'for', 'while', or 'do' after label, got IfKeyword")]
    public void Error_ReportsDescriptorIdAndMessage(string source, string expectedId, string expectedMessage)
    {
        var diagnostic = SingleParserDiagnostic(source);

        Assert.Equal(expectedId, diagnostic.Descriptor.Id);
        Assert.Equal(expectedMessage, diagnostic.Message);
    }

    /// <summary>
    /// Cases where recovery reports further errors after the first; only the
    /// first diagnostic is pinned, since recovery behavior is out of scope here.
    /// </summary>
    [Theory]
    [InlineData("func F(a: 1) { }", "SILK1003", "Expected type, got IntegerLiteral")]
    [InlineData("func (", "SILK1007", "Expected function name")]
    [InlineData("import ;", "SILK1010", "Expected identifier")]
    [InlineData("import a.;", "SILK1011", "Expected identifier after '.'")]
    [InlineData("func F(a Int) { }", "SILK1012", "Expected ':' after parameter name")]
    [InlineData("func F() { do { } }", "SILK1012", "Expected 'while' after do block")]
    public void CascadingError_ReportsDescriptorIdAndMessageFirst(string source, string expectedId, string expectedMessage)
    {
        var diagnostic = FirstParserDiagnostic(source);

        Assert.Equal(expectedId, diagnostic.Descriptor.Id);
        Assert.Equal(expectedMessage, diagnostic.Message);
    }

    [Fact]
    public void EveryDescriptor_IsCoveredByAnErrorCase()
    {
        var covered = new[] { nameof(Error_ReportsDescriptorIdAndMessage), nameof(CascadingError_ReportsDescriptorIdAndMessageFirst) }
            .SelectMany(name => typeof(ParserDiagnosticTests).GetMethod(name)!.GetCustomAttributes<InlineDataAttribute>())
            .Select(a => (string)a.GetData(null!).Single()[1])
            .ToHashSet();

        Assert.All(AllDescriptors(), d => Assert.Contains(d.Id, covered));
    }

    [Fact]
    public void ExpectedToken_ReportsAtOffendingToken()
    {
        var diagnostic = SingleParserDiagnostic("func F(a: Int { }");

        Assert.Equal(ParserDiagnostics.ExpectedToken, diagnostic.Descriptor);
        Assert.Equal(new TextSpan(14, 1), diagnostic.Span);
    }
}
