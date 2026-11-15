using System.Diagnostics;
using System.Reflection;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// Each parser error kind has its own descriptor; these tests pin the ID and
/// wording reported for at least one case of every descriptor.
/// </summary>
public sealed class ParserDiagnosticTests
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
        typeof(DiagnosticDescriptors.Parser)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(DiagnosticDescriptor))
            .Select(f => Assert.IsType<DiagnosticDescriptor>(f.GetValue(null)))
            .ToList();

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
    [InlineData("func F(a: Int { }", "SILK1001", "Expected ')', got '{'")]
    [InlineData("func F(a: Int", "SILK1001", "Expected ')', got end of file")]
    // SILK1002 UnexpectedToken: at top level and where an expression is required
    [InlineData("+", "SILK1002", "Unexpected '+'")]
    [InlineData("func F() = )", "SILK1002", "Unexpected ')'")]
    [InlineData("}", "SILK1002", "Unexpected '}'")]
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
    [InlineData("func F() { outer@ if }", "SILK1015", "Expected 'for', 'while', or 'do' after label, got 'if'")]
    // SILK1017 ExpectedTernaryBranch
    [InlineData("func F(c: Bool) = c ? 1 :", "SILK1017", "Expected an expression after ':' in a ternary")]
    // SILK1018 ExpectedExpression
    [InlineData("func F() = (1 + )", "SILK1018", "Expected expression, got ')'")]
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
    [InlineData("func F(a: 1) { }", "SILK1003", "Expected type, got '1'")]
    [InlineData("func F(a: Int b) { }", "SILK1001", "Expected ')', got 'b'")]
    [InlineData("\"a\"", "SILK1002", "Unexpected string")]
    [InlineData("func F(a: \"abc\") { }", "SILK1003", "Expected type, got string")]
    [InlineData("func F(a: 'x') { }", "SILK1003", "Expected type, got character literal")]
    [InlineData("func F(a: \"\"\"\nhello\n\"\"\") { }", "SILK1003", "Expected type, got raw string")]
    [InlineData("func (", "SILK1007", "Expected function name")]
    [InlineData("import ;", "SILK1010", "Expected identifier")]
    [InlineData("import a.;", "SILK1011", "Expected identifier after '.'")]
    [InlineData("func F(a Int) { }", "SILK1012", "Expected ':' after parameter name")]
    [InlineData("func F() { do { } }", "SILK1012", "Expected 'while' after 'do' block")]
    [InlineData("func F() = stackalloc Int 3", "SILK1012", "Expected '[' after 'stackalloc' type")]
    [InlineData("func F() = stackalloc Int[3", "SILK1012", "Expected ']' after 'stackalloc' size")]
    [InlineData("func F() { try { } catch e Int { } }", "SILK1012", "Expected ':' after 'catch' parameter name")]
    [InlineData("func F() = object : Foo", "SILK1012", "Expected '{' after 'object' header")]
    [InlineData("func F() = object { ", "SILK1012", "Expected '}' after 'object' body")]
    [InlineData("class C { subscript(i: Int) Int { } }", "SILK1012", "Expected ':' after 'subscript' parameters")]
    [InlineData("\"it's text ${y} and more\"", "SILK1002", "Unexpected string")]
    public void CascadingError_ReportsDescriptorIdAndMessageFirst(string source, string expectedId, string expectedMessage)
    {
        var diagnostic = FirstParserDiagnostic(source);

        Assert.Equal(expectedId, diagnostic.Descriptor.Id);
        Assert.Equal(expectedMessage, diagnostic.Message);
    }

    [Fact]
    public void EveryDescriptor_IsCoveredByAnErrorCase()
    {
        string[] cases = [nameof(Error_ReportsDescriptorIdAndMessage), nameof(CascadingError_ReportsDescriptorIdAndMessageFirst)];
        var covered = cases
            .Select(name => typeof(ParserDiagnosticTests).GetMethod(name) ?? throw new UnreachableException())
            .SelectMany(method => method.GetCustomAttributes<InlineDataAttribute>().Select(a => Assert.IsType<string>(a.GetData(method).Single()[1])))
            .ToHashSet();

        Assert.All(AllDescriptors(), d => Assert.Contains(d.Id, covered));
    }

    [Fact]
    public void ExpectedToken_ReportsWhereTheTokenIsMissing()
    {
        var diagnostic = SingleParserDiagnostic("func F(a: Int { }");

        Assert.Equal(DiagnosticDescriptors.Parser.ExpectedToken, diagnostic.Descriptor);
        Assert.Equal(new TextSpan(13, 0), diagnostic.Span);
    }

    [Theory]
    [InlineData("func F() {\n    let s = \"\"\"abc\nline two\n")]
    [InlineData("func F() { let s = \"\"\"abc }")]
    [InlineData("func F() { }\n\"\"\"abc")]
    public void UnterminatedRawString_IsReportedOnceByTheLexer(string source)
    {
        var lexer = new Silk.Compiler.Lexer.Lexer(SourceText.From(source));
        var parser = new Silk.Compiler.Syntax.Parser(lexer);
        parser.Parse();

        // The parser skips the invalid token the lexer already reported, adding nothing there.
        var unterminated = Assert.Single(parser.Diagnostics, d => d.Descriptor == DiagnosticDescriptors.Lexer.UnterminatedString);
        Assert.DoesNotContain(parser.Diagnostics, d => d.Descriptor == DiagnosticDescriptors.Parser.UnexpectedToken);
        Assert.Equal(source.IndexOf("\"\"\"", StringComparison.Ordinal), unterminated.Span.Start);
    }
}
