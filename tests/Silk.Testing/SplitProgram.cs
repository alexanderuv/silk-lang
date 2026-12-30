namespace Silk.Testing;

/// <summary>
/// A program that is compiled in two ways: as one, and with a part of it in a library. Both have to behave alike.
/// </summary>
/// <param name="Library">The declarations that are in the library.</param>
/// <param name="Program">The rest of the program, with its <c>Main</c>.</param>
internal sealed record SplitProgram(string Library, string Program)
{
    /// <summary>
    /// Gets the declarations of a library in another language below all others, which is one in both ways. It is written in Silk.
    /// </summary>
    public string? OtherLanguage { get; init; }

    /// <summary>
    /// Gets declarations between the library and the program. In one program they are part of it; with the library, they are
    /// an assembly of another language. They are written in Silk.
    /// </summary>
    public string? Between { get; init; }

    /// <summary>
    /// Asserts that the program prints <paramref name="expected"/>, or has these errors, in both ways
    /// (see <see cref="ProgramRunner.FindOutcomeAsync"/>).
    /// </summary>
    public async Task AssertSameAsync(string expected)
    {
        var (whole, split) = await CompileAsync();
        Assert.Equal(expected, whole);
        Assert.Equal(expected, split);
    }

    /// <summary>
    /// Asserts that the program does <paramref name="whole"/> as one program and <paramref name="split"/> with the library. Only
    /// where that difference is accepted.
    /// </summary>
    public async Task AssertDiffersAsync(string whole, string split) => Assert.Equal((whole, split), await CompileAsync());

    /// <summary>
    /// Pins what the program does while the bug of <paramref name="issue"/> is open. Once it is fixed, this fails, and
    /// <see cref="AssertSameAsync"/> replaces it.
    /// </summary>
    /// <param name="issue">The number of the issue.</param>
    /// <param name="expected">What the program should print, or its errors.</param>
    /// <param name="whole">What it does as one program.</param>
    /// <param name="split">What it does with the library.</param>
    public async Task AssertKnownBugAsync(int issue, string expected, string whole, string split)
    {
        Assert.False(whole == expected && split == expected, $"Nothing is wrong, so #{issue} needs no pin.");
        Assert.Equal((whole, split), await CompileAsync());
    }

    private async Task<(string Whole, string Split)> CompileAsync()
    {
        // The program comes first, so that its errors are at the same place in both ways.
        using var otherLanguage = OtherLanguage is null ? null : SilkLibrary.OfAnotherLanguage("Other", WithMain(OtherLanguage), TestReferences.WithLibrary);
        var options = otherLanguage?.Options ?? TestReferences.WithLibrary;
        var whole = await ProgramRunner.FindOutcomeAsync($"{Program}\n{Library}\n{Between}", options);

        using var library = new SilkLibrary("Lib", WithMain(Library), options);
        using var between = Between is null ? null : SilkLibrary.OfAnotherLanguage("Between", WithMain(Between), library.Options);
        return (whole, await ProgramRunner.FindOutcomeAsync(Program, between?.Options ?? library.Options));
    }

    private static string WithMain(string declarations) => $"{declarations}\nfunc Main() {{ }}";
}
