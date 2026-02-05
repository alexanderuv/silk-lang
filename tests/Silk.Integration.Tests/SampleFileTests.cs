using Silk.Compiler.Lexer;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using Xunit;

namespace Silk.Integration.Tests;

/// <summary>
/// Integration tests that parse all .silk fixture files.
/// Valid fixtures should parse without errors.
/// Malformed fixtures should produce errors but not crash.
/// Failing tests indicate parser bugs that need to be fixed.
/// </summary>
public class SampleFileTests
{
    private static readonly string FixturesDirectory = GetFixturesDirectory();

    private static string GetFixturesDirectory()
    {
        // Navigate from test assembly location to fixtures directory
        var dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "tests", "Silk.Integration.Tests", "fixtures")))
        {
            dir = Directory.GetParent(dir)?.FullName;
        }
        return dir != null
            ? Path.Combine(dir, "tests", "Silk.Integration.Tests", "fixtures")
            : throw new DirectoryNotFoundException("Could not find fixtures directory");
    }

    public static IEnumerable<object[]> ValidFixtureFiles()
    {
        if (!Directory.Exists(FixturesDirectory))
            yield break;

        foreach (var dir in Directory.GetDirectories(FixturesDirectory))
        {
            // Skip malformed directory
            if (Path.GetFileName(dir) == "malformed")
                continue;

            foreach (var file in Directory.GetFiles(dir, "*.silk"))
            {
                var relativePath = Path.GetRelativePath(FixturesDirectory, file);
                yield return new object[] { relativePath, file };
            }
        }
    }

    public static IEnumerable<object[]> MalformedFixtureFiles()
    {
        var malformedDir = Path.Combine(FixturesDirectory, "malformed");
        if (!Directory.Exists(malformedDir))
            yield break;

        foreach (var file in Directory.GetFiles(malformedDir, "*.silk"))
        {
            var relativePath = Path.GetRelativePath(FixturesDirectory, file);
            yield return new object[] { relativePath, file };
        }
    }

    [Theory]
    [MemberData(nameof(ValidFixtureFiles))]
    public void ValidFixture_ParsesWithoutErrors(string name, string filePath)
    {
        // Arrange
        var source = File.ReadAllText(filePath);
        var lexer = new Lexer(SourceText.From(source));
        var parser = new Parser(lexer);

        // Act
        var unit = parser.Parse();

        // Assert
        Assert.NotNull(unit);
        Assert.Empty(parser.Diagnostics);
    }

    [Theory]
    [MemberData(nameof(MalformedFixtureFiles))]
    public void MalformedFixture_ParsesWithErrorsButDoesNotCrash(string name, string filePath)
    {
        // Arrange
        var source = File.ReadAllText(filePath);
        var lexer = new Lexer(SourceText.From(source));
        var parser = new Parser(lexer);

        // Act - should not throw
        var unit = parser.Parse();

        // Assert - parser should recover and produce a result
        Assert.NotNull(unit);
        // Malformed files are expected to have errors
        Assert.NotEmpty(parser.Diagnostics);
    }

    [Fact]
    public void FixturesDirectory_Exists()
    {
        Assert.True(Directory.Exists(FixturesDirectory), $"Fixtures directory not found at {FixturesDirectory}");
    }

    [Fact]
    public void FixturesDirectory_ContainsFiles()
    {
        var files = Directory.GetFiles(FixturesDirectory, "*.silk", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
    }
}
