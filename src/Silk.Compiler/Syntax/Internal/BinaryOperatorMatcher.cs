using System.Diagnostics.CodeAnalysis;
using Silk.Compiler.Lexer;

namespace Silk.Compiler.Syntax.Internal;

/// <summary>
/// Parser-only longest-prefix matcher for binary operators. Operates over a token
/// list at a given position and returns the longest <see cref="BinaryOperatorInfo"/>
/// whose <see cref="BinaryOperatorInfo.TokenSequence"/> matches there. The tokens of a
/// multi-token operator must be written against each other, with no trivia between them.
/// </summary>
internal static class BinaryOperatorMatcher
{
    /// <summary>
    /// Tries to match a binary operator at <paramref name="position"/> in <paramref name="tokens"/>.
    /// Returns the entry with the longest matching prefix, or <c>false</c> if none match.
    /// </summary>
    public static bool TryMatch(IReadOnlyList<Token> tokens, int position, [NotNullWhen(true)] out BinaryOperatorInfo? info)
    {
        // Entries are sorted by descending TokenSequence length, so the first match
        // is the longest prefix.
        foreach (var entry in BinaryOperatorTable.Entries)
        {
            if (Matches(tokens, position, entry))
            {
                info = entry;
                return true;
            }
        }
        info = null;
        return false;
    }

    private static bool Matches(IReadOnlyList<Token> tokens, int position, BinaryOperatorInfo entry)
    {
        var seq = entry.TokenSequence;
        if (position + seq.Length > tokens.Count)
            return false;
        for (var i = 0; i < seq.Length; i++)
        {
            if (tokens[position + i].Kind != seq[i]
                || (i > 0 && !tokens[position + i - 1].IsJoinedTo(tokens[position + i])))
                return false;
        }
        return true;
    }
}
