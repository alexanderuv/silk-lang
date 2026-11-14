using System.Linq;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Xunit;

namespace Silk.Compiler.Tests.Syntax;

/// <summary>
/// Invariants for <see cref="BinaryOperatorTable"/>. These tests fire at first use
/// and are the safety net against the "added a kind, forgot a row" bug.
/// </summary>
public sealed class BinaryOperatorTableTests
{
    [Fact]
    public void EveryBinaryOperatorKind_HasExactlyOneEntry()
    {
        var allKinds = Enum.GetValues<BinaryOperatorKind>();

        foreach (var kind in allKinds)
        {
            Assert.True(
                BinaryOperatorTable.ByKind.ContainsKey(kind),
                $"BinaryOperatorTable.ByKind is missing an entry for {kind}.");
        }

        Assert.Equal(allKinds.Length, BinaryOperatorTable.ByKind.Count);
    }

    [Fact]
    public void EntryKind_MatchesItsDictionaryKey()
    {
        foreach (var (kind, info) in BinaryOperatorTable.ByKind)
        {
            Assert.Equal(kind, info.Kind);
        }
    }

    [Fact]
    public void Spellings_AreUnique()
    {
        var duplicates = BinaryOperatorTable.ByKind.Values
            .GroupBy(info => info.Spelling)
            .Where(group => group.Count() > 1)
            .Select(group => $"{group.Key} -> [{string.Join(", ", group.Select(info => info.Kind))}]")
            .ToList();

        Assert.Empty(duplicates);
    }

    [Fact]
    public void TokenSequences_AreNonEmpty()
    {
        foreach (var (kind, info) in BinaryOperatorTable.ByKind)
        {
            Assert.False(
                info.TokenSequence.IsDefault,
                $"BinaryOperatorTable entry for {kind} has a default TokenSequence.");
            Assert.NotEmpty(info.TokenSequence);
        }
    }

    [Fact]
    public void TokenSequences_ContainOnlyDefinedTokenKinds()
    {
        foreach (var (kind, info) in BinaryOperatorTable.ByKind)
        {
            foreach (var tokenKind in info.TokenSequence)
            {
                Assert.True(
                    Enum.IsDefined(tokenKind),
                    $"BinaryOperatorTable entry for {kind} references undefined TokenKind value {(int)tokenKind}.");
            }
        }
    }
}
