using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Syntax.Parser;

/// <summary>
/// What <see cref="Keywords"/> says a keyword starts is what the parser accepts there, for every keyword.
/// </summary>
public sealed class ParserKeywordStartTests
{
    public static TheoryData<string> All => [.. Enum.GetValues<TokenKind>().Select(Keywords.TextOf).OfType<string>()];

    [Theory]
    [MemberData(nameof(All))]
    public void Declaration_StartsWithTheKeywordsOfTheTable(string keyword)
        => Assert.Equal(
            Keywords.StartsDeclaration(KindOf(keyword)),
            FirstErrorOf($"public {keyword}")?.Descriptor != DiagnosticDescriptors.Parser.ExpectedDeclarationAfterModifiers);

    [Theory]
    [MemberData(nameof(All))]
    public void Member_StartsWithTheKeywordsOfTheTable(string keyword)
        => Assert.Equal(
            Keywords.StartsMember(KindOf(keyword)),
            FirstErrorOf($"class C {{\npublic {keyword}\n}}")?.Descriptor != DiagnosticDescriptors.Parser.ExpectedMemberDeclaration);

    [Theory]
    [MemberData(nameof(All))]
    public void Expression_StartsWithTheKeywordsOfTheTableAndNames(string keyword)
        => Assert.Equal(
            Keywords.StartsExpression(KindOf(keyword)) || Keywords.IsSoft(KindOf(keyword)),
            FirstErrorOf($"let x = {keyword}")?.Message != $"Expected expression, got '{keyword}'");

    /// <summary>
    /// A loop that the table left out would be refused as an expression, like any other keyword, so its keywords are listed here.
    /// </summary>
    [Fact]
    public void Loop_StartsWithTheKeywordsOfTheGrammar()
        => Assert.Equal(["do", "for", "while"], Enum.GetValues<TokenKind>().Where(Keywords.StartsLoop).Select(Keywords.TextOf));

    private static TokenKind KindOf(string keyword) => Keywords.KindOf(keyword)!.Value;

    private static Diagnostic? FirstErrorOf(string source)
    {
        var parser = new Silk.Compiler.Syntax.Parser(new Silk.Compiler.Lexer.Lexer(SourceText.From(source)));
        parser.Parse();
        return parser.Diagnostics.FirstOrDefault();
    }
}
