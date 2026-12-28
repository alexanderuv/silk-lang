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
    // A constructor needs a body, on its line or the next
    [InlineData("class C { init(x: Int) }", "SILK1001", "Expected '{', got '}'")]
    [InlineData("class C { init(x: Int)\nfunc F() { } }", "SILK1001", "Expected '{', got 'func'")]
    [InlineData("struct S { init() = 1 }", "SILK1001", "Expected '{', got '='")]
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
    // A parameter must follow a comma, which cannot end the list
    [InlineData("struct S(let X: Int,)", "SILK1007", "Expected parameter name")]
    [InlineData("class C(let X: Int,)", "SILK1007", "Expected parameter name")]
    [InlineData("func F(a: Int,) { }", "SILK1007", "Expected parameter name")]
    [InlineData("struct S { func F(a: Int,) { } }", "SILK1007", "Expected parameter name")]
    [InlineData("class C { init(a: Int,) { } }", "SILK1007", "Expected parameter name")]
    [InlineData("class C { subscript(a: Int,): Int { get() = 1 } }", "SILK1007", "Expected parameter name")]
    // SILK1008 ExpectedLabelName
    [InlineData("func F() { self@ }", "SILK1008", "Expected label name after '@'")]
    [InlineData("func F() { super@ }", "SILK1008", "Expected label name after '@'")]
    [InlineData("func F() { super<A>@.F() }", "SILK1008", "Expected label name after '@'")]
    [InlineData("func F() { return@ }", "SILK1008", "Expected label name after '@'")]
    // SILK1009 ExpectedKeyPathMember
    [InlineData("func F() = \\Foo.", "SILK1009", "Expected member name after '.' in key path")]
    // SILK1013 ExpectedDeclarationAfterModifiers
    [InlineData("public 1", "SILK1013", "Expected declaration after modifiers")]
    // SILK1014 ExpectedMemberDeclaration
    [InlineData("class C { public 1 }", "SILK1014", "Expected member declaration")]
    [InlineData("struct S { deinit { } }", "SILK1014", "Expected member declaration")]
    [InlineData("struct S { public deinit { let x = 1 }\nfunc F() { } }", "SILK1014", "Expected member declaration")]
    [InlineData("class C { deinit { } }", "SILK1014", "Expected member declaration")]
    [InlineData("class C { let P: Int\ndeinit { let x = 1 }\nfunc F() { } }", "SILK1014", "Expected member declaration")]
    [InlineData("struct S { extension Int { func F() { } } }", "SILK1014", "Expected member declaration")]
    [InlineData("interface I { extension Int { } }", "SILK1014", "Expected member declaration")]
    [InlineData("interface I { object O { } }", "SILK1014", "Expected member declaration")]
    [InlineData("extension Int { extension String { } }", "SILK1014", "Expected member declaration")]
    [InlineData("extension Int { object O { } }", "SILK1014", "Expected member declaration")]
    // SILK1015 ExpectedLoopAfterLabel
    [InlineData("func F() { outer@ if }", "SILK1015", "Expected 'for', 'while', or 'do' after label, got 'if'")]
    // SILK1017 ExpectedTernaryBranch
    [InlineData("func F(c: Bool) = c ? 1 :", "SILK1017", "Expected an expression after ':' in a ternary")]
    // SILK1022 AccessorsInBraces and SILK1023 RepeatedAccessor
    [InlineData("class C { var A: Int { get() = 1 } }", "SILK1022", "Property accessors are written without braces; remove the '{' and '}' around them")]
    [InlineData("class C { var A: Int get() = 1 get() = 2 }", "SILK1023", "A property can have only one 'get'")]
    // SILK1024 KeywordAsName
    [InlineData("let out = 1", "SILK1024", "'out' is a keyword; write '`out`' to use it as a name")]
    // SILK1001, SILK1002, SILK1003, SILK1007, SILK1010, SILK1011 and SILK1012 in further positions
    [InlineData("func F(a: 1) { }", "SILK1003", "Expected type, got '1'")]
    [InlineData("func F(a: Int b) { }", "SILK1001", "Expected ')', got 'b'")]
    [InlineData("func F(a: vararg Int) { }", "SILK1003", "Expected type, got 'vararg'")]
    [InlineData("func F(vararg vararg a: Int) { }", "SILK1007", "Expected parameter name")]
    [InlineData("func F(ref a: Int) { }", "SILK1007", "Expected parameter name")]
    [InlineData("func F(mutating a: Int) { }", "SILK1007", "Expected parameter name")]
    [InlineData("func F(a: mutating Int) { }", "SILK1003", "Expected type, got 'mutating'")]
    [InlineData("func F(a: ref mutating Int) { }", "SILK1003", "Expected type, got 'mutating'")]
    [InlineData("class C(ref a: Int)", "SILK1007", "Expected parameter name")]
    [InlineData("class C(vararg vararg a: Int)", "SILK1007", "Expected parameter name")]
    [InlineData("struct S(vararg private a: Int)", "SILK1007", "Expected parameter name")]
    [InlineData("\"a\"", "SILK1002", "Unexpected string")]
    [InlineData("func F(a: \"abc\") { }", "SILK1003", "Expected type, got string")]
    [InlineData("func F(a: 'x') { }", "SILK1003", "Expected type, got character literal")]
    [InlineData("func F(a: \"\"\"\nhello\n\"\"\") { }", "SILK1003", "Expected type, got raw string")]
    [InlineData("func (", "SILK1007", "Expected function name")]
    [InlineData("import ;", "SILK1010", "Expected identifier")]
    [InlineData("import a.;", "SILK1011", "Expected identifier after '.'")]
    [InlineData("func F() { }\nimport a", "SILK1018", "An import must come before every other declaration")]
    [InlineData("import a\nnamespace b", "SILK1019", "'namespace' must come before every import and declaration")]
    [InlineData("namespace a\nnamespace b", "SILK1020", "A file can have only one 'namespace'")]
    [InlineData("func F(a Int) { }", "SILK1012", "Expected ':' after parameter name")]
    [InlineData("func F() { do { } }", "SILK1012", "Expected 'while' after 'do' block")]
    [InlineData("func F() = stackalloc Int 3", "SILK1012", "Expected '[' after 'stackalloc' type")]
    [InlineData("func F() = stackalloc Int[3", "SILK1012", "Expected ']' after 'stackalloc' size")]
    [InlineData("func F() { try { } catch e Int { } }", "SILK1012", "Expected ':' after 'catch' parameter name")]
    [InlineData("func F() = object : Foo", "SILK1012", "Expected '{' after 'object' header")]
    [InlineData("func F() = object { ", "SILK1012", "Expected '}' after 'object' body")]
    [InlineData("class C { subscript(i: Int) Int { } }", "SILK1012", "Expected ':' after 'subscript' parameters")]
    [InlineData("\"it's text ${y} and more\"", "SILK1002", "Unexpected string")]
    public void Error_ReportsDescriptorIdAndMessage(string source, string expectedId, string expectedMessage)
    {
        var diagnostic = SingleParserDiagnostic(source);

        Assert.Equal(expectedId, diagnostic.Descriptor.Id);
        Assert.Equal(expectedMessage, diagnostic.Message);
    }

    [Theory]
    // SILK0001 InvalidCharacter: where a value, name, type, operator, separator or declaration is due
    [InlineData("let x = #5", "SILK0001", "#")]
    [InlineData("let $Size: Int = 1", "SILK0001", "$")]
    [InlineData("let x = 😀", "SILK0001", "😀")]
    [InlineData("let x: #Int = 1", "SILK0001", "#")]
    [InlineData("let x = 1 # 2", "SILK0001", "#")]
    [InlineData("#", "SILK0001", "#")]
    [InlineData("import #", "SILK0001", "#")]
    [InlineData("import a #", "SILK0001", "#")]
    [InlineData("func F(#a: Int) { }", "SILK0001", "#")]
    [InlineData("func F(a: Int #) { }", "SILK0001", "#")]
    [InlineData("func F() # { }", "SILK0001", "#")]
    [InlineData("func F() { # }", "SILK0001", "#")]
    [InlineData("func F() { G() # H() }", "SILK0001", "#")]
    [InlineData("func F() { G(1 # 2) }", "SILK0001", "#")]
    [InlineData("func F() { when (1) { 1 -> 2 # } }", "SILK0001", "#")]
    [InlineData("func F() = \"${#}\"", "SILK0001", "#")]
    [InlineData("class # { }", "SILK0001", "#")]
    [InlineData("class C # { }", "SILK0001", "#")]
    [InlineData("class C { # }", "SILK0001", "#")]
    [InlineData("class C { let x: Int # }", "SILK0001", "#")]
    [InlineData("class C { public # }", "SILK0001", "#")]
    // SILK0002 UnterminatedString: a raw one is no value, and an empty one ends where the file does
    [InlineData("let x = \"\"\"abc", "SILK0002", "\"\"\"abc")]
    [InlineData("func F() { }\n\"\"\"abc", "SILK0002", "\"\"\"abc")]
    [InlineData("func F() { G(\"", "SILK0002", "")]
    // SILK0004 NumericOverflow, SILK0006 InvalidCharacterLiteral, SILK0007 InvalidNumericLiteral,
    // SILK0009 UnterminatedEscapedIdentifier and SILK0010 InvalidEscapedIdentifier
    [InlineData("func F() { G() 99999999999999999999 }", "SILK0004", "99999999999999999999")]
    [InlineData("func F(a: 'ab') { }", "SILK0006", "'ab'")]
    [InlineData("let x = 0x", "SILK0007", "0x")]
    [InlineData("func F() { G() `a }", "SILK0009", "`a")]
    [InlineData("func F() { G() `` }", "SILK0010", "``")]
    public void LexerError_IsTheOnlyOneAtItsPosition(string source, string expectedId, string expectedText)
    {
        var diagnostic = SingleParserDiagnostic(source);

        Assert.Equal(expectedId, diagnostic.Descriptor.Id);
        var start = expectedText.Length == 0 ? source.Length : source.IndexOf(expectedText, StringComparison.Ordinal);
        Assert.Equal(new TextSpan(start, expectedText.Length), diagnostic.Span);
    }

    [Theory]
    [InlineData("func F() = \"${1 +\nfunc G() = 1")]
    [InlineData("func F() = \"${(1\nfunc G() = 1")]
    public void InterpolationCutOffAtItsLineBreak_IsReportedOnlyAsAnUnterminatedString(string source)
    {
        var diagnostic = SingleParserDiagnostic(source);

        Assert.Equal("Unterminated string literal", diagnostic.Message);
        Assert.Equal(new TextSpan(source.IndexOf('\n', StringComparison.Ordinal), 0), diagnostic.Span);
    }

    [Fact]
    public void ParserErrorAwayFromALexerError_IsStillReported()
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From("let x = ) #\nlet y = #\nlet z = )")));
        parser.Parse();

        Assert.Equal(
            ["Invalid character '#'", "Invalid character '#'", "Unexpected ')'", "Unexpected ')'"],
            parser.Diagnostics.Select(static d => d.Message));
    }

    [Theory]
    [InlineData("a[]", "Unexpected ']'")]
    [InlineData("a[0, ]", "Unexpected ']'")]
    [InlineData("a?[]", "Unexpected ']'")]
    [InlineData("a[i: 0]", "Expected ']', got ':'")]
    public void SubscriptWithoutAnArgumentOrWithANamedOne_IsAnError(string expression, string expected)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From($"func F() {{ {expression} }}")));
        parser.Parse();

        Assert.Equal(expected, parser.Diagnostics.First().Message);
    }

    [Fact]
    public void EveryDescriptor_IsCoveredByAnErrorCase()
    {
        string[] cases = [nameof(Error_ReportsDescriptorIdAndMessage)];
        var covered = cases
            .Select(name => typeof(ParserDiagnosticTests).GetMethod(name) ?? throw new UnreachableException())
            .SelectMany(method => method.GetCustomAttributes<InlineDataAttribute>().Select(a => Assert.IsType<string>(a.GetData(method).Single()[1])))
            // Its source is too long to write out, so NestingErrorTests covers it.
            .Append(DiagnosticDescriptors.Parser.NestingTooDeep.Id)
            .ToHashSet();

        Assert.All(AllDescriptors(), d => Assert.Contains(d.Id, covered));
    }

    [Fact]
    public void ExpectedToken_ReportsAtOffendingToken()
    {
        var diagnostic = SingleParserDiagnostic("func F(a: Int { }");

        Assert.Equal(DiagnosticDescriptors.Parser.ExpectedToken, diagnostic.Descriptor);
        Assert.Equal(new TextSpan(14, 1), diagnostic.Span);
    }

    /// <summary>
    /// The word of another language is an ordinary name that the file declares, or what Silk calls it does not work there.
    /// </summary>
    [Theory]
    [InlineData("func F() { let val = 1; val y = 3 }")]
    [InlineData("val x = 1\nfunc F(val: Int) { }")]
    [InlineData("func F() { fun G() { } }")]
    [InlineData("func F() { for val x in 1..3 { } }")]
    [InlineData("func F() { `val` x = 1 }")]
    [InlineData("func F(val x: Int) { }")]
    [InlineData("fun ()")]
    [InlineData("using static System.Math")]
    [InlineData("using T = System.Text")]
    [InlineData("class A { using System }")]
    [InlineData("import System.Text.* as T")]
    [InlineData("namespace A.*")]
    [InlineData("class A : object")]
    [InlineData("class Any\nfunc F(a: object) { }")]
    [InlineData("let x: object A { }")]
    [InlineData("class A { let x:\nobject B { } }")]
    [InlineData("class A { A(3) }")]
    [InlineData("class A { B(x: Int) { } }")]
    [InlineData("interface I { constructor() { } }")]
    [InlineData("func F() { G() -> 1 }")]
    public void WordOfAnotherLanguage_HasNoNoteWhereItIsNotMeant(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();

        Assert.Empty(Assert.Single(parser.Diagnostics).Notes);
    }

    [Fact]
    public void InterpolationCutOffByAStringInsideIt_IsDescribedAsTheEndOfTheString()
    {
        const string source = "func F() = \"${(1 + \"a\nfunc G() = 1";
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();

        // The inner string is reported at its content, and the missing ')' at the line break.
        Assert.Collection(
            parser.Diagnostics,
            d =>
            {
                Assert.Equal("Unterminated string literal", d.Message);
                Assert.Equal(new TextSpan(source.IndexOf('a', StringComparison.Ordinal), 1), d.Span);
            },
            d =>
            {
                Assert.Equal("Expected ')', got end of string", d.Message);
                Assert.Equal(new TextSpan(source.IndexOf('\n', StringComparison.Ordinal), 0), d.Span);
            });
    }
}
