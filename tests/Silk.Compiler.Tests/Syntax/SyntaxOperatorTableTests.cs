using System.Linq;
using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Xunit;

namespace Silk.Compiler.Tests.Syntax;

/// <summary>
/// Invariants for <see cref="UnaryOperatorTable"/>, <see cref="AssignmentOperatorTable"/>
/// and the parser's infix operator table, which together hold every operator's spelling,
/// token sequence and, for infix forms, precedence and parse function.
/// </summary>
public sealed class SyntaxOperatorTableTests
{
    [Fact]
    public void EveryUnaryOperatorKind_HasAnEntryOfItsOwnKind()
    {
        var allKinds = Enum.GetValues<UnaryOperatorKind>();

        Assert.Equal(allKinds.Length, UnaryOperatorTable.ByKind.Count);
        foreach (var kind in allKinds)
            Assert.Equal(kind, UnaryOperatorTable.ByKind[kind].Kind);
    }

    [Theory]
    [InlineData(UnaryOperatorKind.Plus, "+")]
    [InlineData(UnaryOperatorKind.Minus, "-")]
    [InlineData(UnaryOperatorKind.Not, "!")]
    [InlineData(UnaryOperatorKind.PrefixIncrement, "++")]
    [InlineData(UnaryOperatorKind.PrefixDecrement, "--")]
    [InlineData(UnaryOperatorKind.PostfixIncrement, "++")]
    [InlineData(UnaryOperatorKind.PostfixDecrement, "--")]
    [InlineData(UnaryOperatorKind.NotNull, "!!")]
    public void UnaryOperator_IsSpelledByItsTokens(Enum kind, string spelling)
    {
        var info = UnaryOperatorTable.ByKind[(UnaryOperatorKind)kind];

        Assert.Equal(spelling, info.Spelling);
        Assert.Equal(spelling.Length, info.TokenSequence.Length);
    }

    [Fact]
    public void EveryAssignmentOperatorKind_HasAnEntryOfItsOwnKind()
    {
        var allKinds = Enum.GetValues<AssignmentOperatorKind>();

        Assert.Equal(allKinds.Length, AssignmentOperatorTable.ByKind.Count);
        foreach (var kind in allKinds)
            Assert.Equal(kind, AssignmentOperatorTable.ByKind[kind].Kind);
    }

    [Theory]
    [InlineData(AssignmentOperatorKind.Assign, "=", null)]
    [InlineData(AssignmentOperatorKind.AddAssign, "+=", BinaryOperatorKind.Add)]
    [InlineData(AssignmentOperatorKind.SubtractAssign, "-=", BinaryOperatorKind.Subtract)]
    [InlineData(AssignmentOperatorKind.MultiplyAssign, "*=", BinaryOperatorKind.Multiply)]
    [InlineData(AssignmentOperatorKind.DivideAssign, "/=", BinaryOperatorKind.Divide)]
    [InlineData(AssignmentOperatorKind.ModuloAssign, "%=", BinaryOperatorKind.Modulo)]
    public void AssignmentOperator_HasItsSpellingTokensAndCompoundOperator(
        Enum kind, string spelling, Enum? compound)
    {
        var info = AssignmentOperatorTable.ByKind[(AssignmentOperatorKind)kind];

        Assert.Equal(spelling, info.Spelling);
        Assert.Equal(spelling.Length, info.TokenSequence.Length);
        Assert.Equal(TokenKind.Equals, info.TokenSequence[^1]);
        Assert.Equal((BinaryOperatorKind?)compound, info.Compound);
    }

    [Fact]
    public void InfixTable_HoldsEveryBinaryPostfixAndAssignmentOperator()
    {
        var entries = Silk.Compiler.Syntax.Parser.InfixOperators.Values.SelectMany(group => group).ToList();

        foreach (var binary in BinaryOperatorTable.ByKind.Values)
        {
            var entry = Assert.Single(entries, entry => entry.Tokens.SequenceEqual(binary.TokenSequence));
            Assert.Equal(binary.Precedence, entry.Precedence);
            Assert.Equal(binary.Associativity, entry.Associativity);
        }

        foreach (var postfix in UnaryOperatorTable.ByKind.Values.Where(unary => unary.IsPostfix))
        {
            var entry = Assert.Single(entries, entry => entry.Tokens.SequenceEqual(postfix.TokenSequence));
            Assert.Equal(Precedence.Postfix, entry.Precedence);
        }

        foreach (var assignment in AssignmentOperatorTable.ByKind.Values)
        {
            var entry = Assert.Single(entries, entry => entry.Tokens.SequenceEqual(assignment.TokenSequence));
            Assert.Same(assignment, entry.Assignment);
        }
    }

    [Fact]
    public void InfixTable_ParsesExactlyTheEntriesThatBind()
    {
        foreach (var entry in Silk.Compiler.Syntax.Parser.InfixOperators.Values.SelectMany(group => group))
        {
            Assert.Equal(entry.Precedence != Precedence.None, entry.Parse is not null);
        }
    }

    [Fact]
    public void InfixTable_IsKeyedByFirstTokenWithLongestSequenceFirstAndNoDuplicates()
    {
        foreach (var (firstToken, group) in Silk.Compiler.Syntax.Parser.InfixOperators)
        {
            Assert.All(group, entry => Assert.Equal(firstToken, entry.Tokens[0]));
            Assert.Equal(group.OrderByDescending(entry => entry.Tokens.Length), group);
            Assert.Equal(group.Length, group.Select(entry => string.Join(",", entry.Tokens)).Distinct().Count());
        }
    }
}
