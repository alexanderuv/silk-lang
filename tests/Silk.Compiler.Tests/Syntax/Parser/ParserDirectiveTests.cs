using Silk.Compiler.Diagnostics;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Text;
using Silk.Testing;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// The namespace directive and the imports: their aliases, what separates them, and where
/// they belong (rules 4.1, 4.3.1 and 4.3.5).
/// </summary>
public sealed class ParserDirectiveTests
{
    private const string NamespaceFirst = "'namespace' must come before every import and declaration";
    private const string ImportFirst = "An import must come before every other declaration";
    private const string Directives = "Consecutive directives on a line must be separated by ';' or a newline";
    private const string Declarations = "Consecutive declarations on a line must be separated by ';' or a newline";

    /// <summary>
    /// Parses <paramref name="source"/>, asserts that it reports exactly
    /// <paramref name="expected"/>, each written <c>id text: message</c> with the text it is
    /// reported over, and that every token has exactly one owner.
    /// </summary>
    private static CompilationUnit Parse(string source, params string[] expected)
    {
        var text = SourceText.From(source);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(text));
        var unit = parser.Parse();

        Assert.Equal(expected, parser.Diagnostics.Select(diagnostic
            => $"{diagnostic.Descriptor.Id} {source.Substring(diagnostic.Span.Start, diagnostic.Span.Length)}: {diagnostic.Message}"));
        TokenOwnership.AssertEveryTokenHasOneOwner(text, unit);
        return unit;
    }

    private static IEnumerable<string> ImportsOf(CompilationUnit unit) => unit.Imports.Select(static import => import.Name.FullName);

    [Fact]
    public void Import_WithAnAlias_HoldsTheAliasAndItsSpan()
    {
        const string source = "import System.Text.StringBuilder as SB\n";

        var import = Assert.Single(Parse(source).Imports);

        Assert.Equal("System.Text.StringBuilder", import.Name.FullName);
        Assert.Equal("SB", import.Alias?.Value);
        Assert.Equal(new TextSpan(source.IndexOf("SB", StringComparison.Ordinal), 2), import.Alias?.Span);
        Assert.Equal(new TextSpan(source.IndexOf("as", StringComparison.Ordinal), 2), import.AsKeyword?.Span);
        Assert.Equal(new TextSpan(0, source.Length - 1), import.Span);
    }

    [Fact]
    public void Alias_CanBeEscaped()
        => Assert.Equal("object", Assert.Single(Parse("import A.B as `object`").Imports).Alias?.Value);

    [Theory]
    [InlineData("import A.B as", "")]
    [InlineData("import A.B as;", ";")]
    [InlineData("import A.B as 1", "1")]
    [InlineData("import A.B as\nimport C", "import")]
    [InlineData("import A.B as\nfunc F() { }", "func")]
    public void AsWithoutAName_IsOneError(string source, string at)
        => Parse(source, $"SILK1007 {at}: Expected alias name");

    [Theory]
    [InlineData("namespace N; import A; import B as C; func F() { }")]
    [InlineData("namespace N\nimport A\nimport B as C\nfunc F() { }")]
    [InlineData("namespace N;\nimport A;\n\nimport B as C;\nfunc F() { }")]
    [InlineData("namespace N // one\nimport A /* two */\nimport B as C\nfunc F() { }")]
    public void Directives_EndAtASemicolonOrANewLine(string source)
    {
        var unit = Parse(source);

        Assert.Equal("N", unit.NamespaceDirective?.Name.FullName);
        Assert.Equal(["A", "B"], ImportsOf(unit));
        Assert.Equal(source.Count(static c => c == ';'), unit.Semicolons.Length);
        Assert.IsType<FunctionDeclaration>(Assert.Single(unit.Declarations));
    }

    [Fact]
    public void Name_ContinuesOnALineThatStartsWithADot()
        => Assert.Equal(["System.Text", "A.B"], ImportsOf(Parse("import System\n    .Text\nimport A.\n    B")));

    [Theory]
    [InlineData("import A import B", "import")]
    [InlineData("import A as X import B", "import")]
    [InlineData("namespace N import B", "import")]
    public void TwoDirectivesOnALine_AreOneError_AndBothAreKept(string source, string at)
    {
        var offset = source.LastIndexOf(at, StringComparison.Ordinal);
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        var unit = parser.Parse();

        var only = Assert.Single(parser.Diagnostics);
        Assert.Equal(("SILK1006", Directives), (only.Descriptor.Id, only.Message));
        Assert.Equal(new TextSpan(offset, at.Length), only.Span);
        Assert.Equal("B", unit.Imports[^1].Name.FullName);
    }

    [Theory]
    [InlineData("import A func F() { }", "func")]
    [InlineData("namespace N public class C { }", "public")]
    public void DeclarationOnTheLineOfADirective_IsOneError(string source, string at)
        => Assert.IsNotType<ErrorNode>(Assert.Single(Parse(source, $"SILK1006 {at}: {Declarations}").Declarations));

    [Theory]
    [InlineData("import A B\nimport C", "B: Unexpected 'B'")]
    [InlineData("import A(1)\nimport C", "(1): Unexpected '('")]
    [InlineData("import A\nas B\nimport C", "as B: Unexpected 'as'")]
    [InlineData("import A;; import C", ";: Unexpected ';'")]
    public void AnythingElseAfterADirective_IsOneError(string source, string expected)
        => Assert.Equal(["A", "C"], ImportsOf(Parse(source, $"SILK1002 {expected}")));

    [Fact]
    public void ImportOfEveryName_IsASyntaxError() => Parse("import System.Text.*", "SILK1011 *: Expected identifier after '.'");

    [Fact]
    public void ImportAfterADeclaration_IsOneError_AndIsKept()
    {
        var unit = Parse("import A\nfunc F() { }\nimport B as C\nfunc G() { }", $"SILK1018 import: {ImportFirst}");

        Assert.Equal(["A", "B"], ImportsOf(unit));
        Assert.All(unit.Declarations, static declaration => Assert.IsType<FunctionDeclaration>(declaration));
        Assert.Equal(2, unit.Declarations.Length);
    }

    [Fact]
    public void EachMisplacedImport_IsAnError()
        => Parse("func F() { }\nimport A\nimport B", $"SILK1018 import: {ImportFirst}", $"SILK1018 import: {ImportFirst}");

    [Fact]
    public void MisplacedImport_ThatFailsToParse_IsOneError()
        => Parse("func F() { }\nimport 1", "SILK1010 1: Expected identifier");

    [Fact]
    public void ImportAfterTokensThatStartNoDeclaration_IsInItsPlace()
        => Assert.Equal(["A"], ImportsOf(Parse("123\nimport A", "SILK1002 123: Unexpected '123'")));

    [Fact]
    public void NamespaceAfterAnImport_IsOneError_AndIsKept()
    {
        var unit = Parse("import A\nnamespace N\nfunc F() { }", $"SILK1019 namespace: {NamespaceFirst}");

        Assert.Equal("N", unit.NamespaceDirective?.Name.FullName);
        Assert.Equal(["A"], ImportsOf(unit));
        Assert.Equal(new TextSpan(0, unit.EndOfFile.Span.End), unit.Span);
    }

    [Theory]
    [InlineData("func F() { }\nnamespace N", "N")]
    [InlineData("import A; namespace N; func F() { }", "N")]
    [InlineData("import .\nnamespace N", "N", "SILK1010 .: Expected identifier")]
    public void MisplacedNamespace_IsAnError(string source, string kept, params string[] earlier)
        => Assert.Equal(kept, Parse(source, [.. earlier, $"SILK1019 namespace: {NamespaceFirst}"]).NamespaceDirective?.Name.FullName);

    [Theory]
    [InlineData("namespace N\nnamespace M")]
    [InlineData("namespace N\nimport A\nnamespace M")]
    public void SecondNamespace_IsOneError(string source)
        => Assert.Equal("N", Parse(source, "SILK1020 namespace: A file can have only one 'namespace'").NamespaceDirective?.Name.FullName);

    [Theory]
    [InlineData("func F(import: Int) { }\nimport A", "SILK1024 import: 'import' is a keyword; write '`import`' to use it as a name", ImportFirst)]
    [InlineData("class C(public import: Int) { }", "SILK1024 import: 'import' is a keyword; write '`import`' to use it as a name")]
    [InlineData("let namespace = 3", "SILK1024 namespace: 'namespace' is a keyword; write '`namespace`' to use it as a name")]
    [InlineData("namespace My.namespace.X", "SILK1024 namespace: 'namespace' is a keyword; write '`namespace`' to use it as a name")]
    [InlineData("import System.import.Foo\nimport A", "SILK1024 import: 'import' is a keyword; write '`import`' to use it as a name")]
    [InlineData("func F(a: ) = a.import\nfunc G() { }", "SILK1003 ): Expected type, got ')'")]
    public void DirectiveKeywordInsideAConstruct_IsPartOfItsError(string source, string expected, string? misplaced = null)
        => Parse(source, misplaced is null ? [expected] : [expected, $"SILK1018 import: {misplaced}"]);

    [Theory]
    [InlineData("public import A\nimport B")]
    [InlineData("public\nimport A\nimport B")]
    [InlineData("public override import A; import B")]
    public void ModifierBeforeAnImport_IsNoDeclaration(string source)
        => Assert.Equal(["A", "B"], Parse(source, "SILK1013 import: Expected declaration after modifiers").Imports.Select(import => import.Name.FullName));

    [Fact]
    public void ModifierBeforeANamespace_KeepsTheNamespace()
        => Assert.Equal("N", Parse("public namespace N", "SILK1013 namespace: Expected declaration after modifiers").NamespaceDirective?.Name.FullName);

    [Fact]
    public void NamespaceWithoutAName_IsOneError()
        => Assert.Equal(["A"], ImportsOf(Parse("namespace\nimport A", "SILK1010 import: Expected identifier")));
}
