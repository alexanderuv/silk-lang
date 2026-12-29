namespace Silk.Compiler.Text;

/// <summary>
/// Finds the name that a misspelled one was probably meant to be.
/// </summary>
internal static class SimilarName
{
    // Upper instead of lower case is no mistake that counts, and only decides between names that are equally close otherwise.
    private const int CostOfCase = 1;
    private const int CostOfLetter = 1024;
    private const int TooFar = int.MaxValue / 2;

    // Rust allows one wrong letter in three, and the C# editor two from six letters on. The names of .NET are many, and the short ones are
    // alike, so fewer are allowed here: a name that is not meant helps less than none.
    private const int LettersPerMistake = 4;
    private const int MostMistakes = 3;

    /// <summary>
    /// Finds the one of <paramref name="names"/> that is the most similar to <paramref name="written"/>, but not the same.
    /// </summary>
    /// <param name="written">The name that means nothing.</param>
    /// <param name="names">The names that could stand there, in any order, also several times.</param>
    /// <param name="isUsable">Gets whether a name can be used there. It is asked only about names that are similar.</param>
    /// <returns>The name, or <see langword="null"/> if none is close enough or several are equally close.</returns>
    public static string? Find(string written, IEnumerable<string> names, Func<string, bool> isUsable)
    {
        // The shorter name is at most as long as the written one, so this is enough for all that are not too long.
        int[][] rows = [new int[written.Length + MostMistakes + 2], new int[written.Length + MostMistakes + 2], new int[written.Length + MostMistakes + 2]];
        var similar = names
            .Distinct(StringComparer.Ordinal)
            .Select(name => (Name: name, Distance: DistanceBetween(written, name, rows)))
            .Where(static candidate => candidate.Distance is > 0 and < TooFar)
            .GroupBy(static candidate => candidate.Distance, static candidate => candidate.Name)
            .OrderBy(static equallyClose => equallyClose.Key);
        foreach (var equallyClose in similar)
        {
            string[] usable = [.. equallyClose.Where(isUsable).Take(2)];
            if (usable.Length > 0)
                return usable is [var only] ? only : null;
        }

        return null;
    }

    /// <summary>
    /// Gets what it costs to turn one name into the other by adding, removing and replacing letters and swapping two that are next to each
    /// other, or <see cref="TooFar"/> if that takes more mistakes than the shorter name allows.
    /// <paramref name="rows"/> are three that it can write over.
    /// </summary>
    private static int DistanceBetween(string first, string second, int[][] rows)
    {
        var limit = Math.Min(Math.Min(first.Length, second.Length) / LettersPerMistake, MostMistakes);
        var tooMuch = (limit + 1) * CostOfLetter;
        if (Math.Abs(first.Length - second.Length) > limit)
            return TooFar;

        // Each row has the costs from a beginning of the first name to every beginning of the second one. Only those whose lengths differ by
        // no more than the limit matter, and those beside them are too far.
        var (beforePrevious, previous, current) = (rows[0], rows[1], rows[2]);
        for (var j = 0; j <= limit; j++)
            previous[j] = j * CostOfLetter;
        previous[limit + 1] = TooFar;

        for (var i = 1; i <= first.Length; i++)
        {
            var (from, to) = (Math.Max(i - limit, 0), Math.Min(i + limit, second.Length));
            if (from > 0)
                current[from - 1] = TooFar;
            current[to + 1] = TooFar;
            var closest = TooFar;
            for (var j = from; j <= to; j++)
            {
                var cost = previous[j] + CostOfLetter;
                if (j > 0)
                {
                    cost = Math.Min(cost, current[j - 1] + CostOfLetter);
                    cost = Math.Min(cost, previous[j - 1] + CostToReplace(first[i - 1], second[j - 1]));
                }

                if (i > 1 && j > 1 && CostToReplace(first[i - 1], second[j - 2]) + CostToReplace(first[i - 2], second[j - 1]) is var swapped and < CostOfLetter)
                    cost = Math.Min(cost, beforePrevious[j - 2] + CostOfLetter + swapped);
                current[j] = cost;
                closest = Math.Min(closest, cost);
            }

            // What follows only adds to it.
            if (closest >= tooMuch)
                return TooFar;
            (beforePrevious, previous, current) = (previous, current, beforePrevious);
        }

        return previous[second.Length] is var distance && distance < tooMuch ? distance : TooFar;
    }

    private static int CostToReplace(char letter, char other)
        => letter == other ? 0 : char.ToUpperInvariant(letter) == char.ToUpperInvariant(other) ? CostOfCase : CostOfLetter;
}
