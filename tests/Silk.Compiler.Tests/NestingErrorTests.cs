using System.Globalization;
using Silk.Compiler.Tests.Helpers;
using static Silk.Compiler.Tests.Helpers.NestedProgram;

namespace Silk.Compiler.Tests;

/// <summary>
/// Programs that nest too deeply, which an error says once, and where.
/// </summary>
[Collection(DeepStackCollection.Name)]
public sealed class NestingErrorTests
{
    [Theory]
    [MemberData(nameof(NestedProgram.Names), MemberType = typeof(NestedProgram))]
    public void Compile_TooDeep_ReportsItOnce(string shape)
    {
        var ids = IdsOf(Compile(All[shape].Repeat(TooMany)));

        Assert.Equal([TooDeep], ids);
    }

    [Fact]
    public void Compile_LongChain_IsReportedAtItsStart()
        => Assert.Equal(
            ["SILK1021 4:13: The expression is too long or nested too deeply to compile"],
            ErrorsOf(All["calls of members"].Repeat(TooMany)));

    [Fact]
    public void Compile_DeepParentheses_AreReportedWhereTheyAreTooDeep()
    {
        // Two levels are the function and the statement, and the parentheses start at column 13.
        var column = 13 + Nesting.MaxDepth - 2;

        Assert.Equal(
            [string.Create(CultureInfo.InvariantCulture, $"SILK1021 4:{column}: The expression is too long or nested too deeply to compile")],
            ErrorsOf(All["parentheses"].Repeat(TooMany)));
    }

    [Theory]
    [InlineData("'if's", "expression")]
    [InlineData("local functions", "function")]
    [InlineData("classes", "type member")]
    [InlineData("types in parentheses", "type")]
    public void Compile_TooDeep_NamesTheConstruct(string shape, string construct)
        => Assert.Equal(
            $"The {construct} is too long or nested too deeply to compile",
            Assert.Single(Compile(All[shape].Repeat(TooMany))).Message);

    /// <summary>
    /// A chain counts towards the depth of what is around it, however they alternate, so the depth of
    /// the tree is the product of the two here.
    /// </summary>
    [Fact]
    public void Compile_ChainsInParentheses_AddUp()
    {
        var shape = InMain("let s = ", "(", "a", string.Concat(Enumerable.Repeat(" + a", 999)) + ")", 1000);

        Assert.DoesNotContain(TooDeep, IdsOf(Compile(shape.AlmostTooDeep)));
        Assert.Equal([TooDeep], IdsOf(Compile(shape.Repeat(Nesting.MaxDepth / 1000 + 1))));
    }

    [Fact]
    public void Compile_TooDeep_StillReportsTheErrorsOfOtherDeclarations()
    {
        var source = $"func F(): Int {{ return {new string('(', TooMany)} }}\nfunc Main() {{\n    let x: Int = \"text\"\n    let y: Int = F()\n}}\n";

        Assert.Equal([TooDeep, "SILK2009"], IdsOf(Compile(source)));
    }

    /// <summary>
    /// The whole class is abandoned. The <c>}</c> of the member whose <c>{</c> is missing does not close it.
    /// </summary>
    [Fact]
    public void Compile_TooDeep_AfterAMemberWithAMissingOpenBrace_ReportsNoCloseBrace()
    {
        var source = $"class C {{\n    func F() Print(1) }}\n    func G() {{ {new string('(', TooMany)} }}\n}}\nfunc Main() {{ }}\n";

        Assert.Equal(["SILK1014", TooDeep], IdsOf(Compile(source)));
    }
}
