using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.Tests.Diagnostics;

public sealed class DiagnosticDescriptorsTests
{
    private static readonly FrozenDictionary<string, (int Min, int Max)> PhaseRanges = new Dictionary<string, (int Min, int Max)>
    {
        ["Lexer"] = (1, 999),
        ["Parser"] = (1001, 1999),
        ["Binder"] = (2001, 2999),
        ["Emitter"] = (3001, 3999),
        ["Internal"] = (9001, 9999),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static IEnumerable<(string Phase, string Name, DiagnosticDescriptor Descriptor)> AllDescriptors() =>
        typeof(DiagnosticDescriptors)
            .GetNestedTypes(BindingFlags.Public)
            .SelectMany(phase => phase
                .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Where(f => f.FieldType == typeof(DiagnosticDescriptor))
                .Select(f => (phase.Name, f.Name, Assert.IsType<DiagnosticDescriptor>(f.GetValue(null)))));

    [Fact]
    public void Registry_DeclaresDescriptorsForEveryReportingPhase()
    {
        var phases = AllDescriptors().Select(d => d.Phase).Distinct().ToList();

        Assert.Contains("Lexer", phases);
        Assert.Contains("Parser", phases);
        Assert.Contains("Binder", phases);
    }

    [Fact]
    public void Registry_DeclaresDescriptorsOnlyInPhaseClasses()
    {
        var topLevelFields = typeof(DiagnosticDescriptors)
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(DiagnosticDescriptor));

        Assert.Empty(topLevelFields);
    }

    [Fact]
    public void Registry_EveryPhaseClassHasAnIdRange()
    {
        var phases = typeof(DiagnosticDescriptors).GetNestedTypes(BindingFlags.Public).Select(t => t.Name);

        Assert.All(phases, phase => Assert.True(PhaseRanges.ContainsKey(phase), $"No ID range for phase '{phase}'"));
    }

    [Fact]
    public void Registry_NoTwoDescriptorsShareAnId()
    {
        var duplicates = AllDescriptors()
            .GroupBy(d => d.Descriptor.Id)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(d => $"{d.Phase}.{d.Name}"))}")
            .ToList();

        Assert.Empty(duplicates);
    }

    public static TheoryData<string, string> PinnedIds() => new()
    {
        { "SILK0001", DiagnosticDescriptors.Lexer.InvalidCharacter.Id },
        { "SILK0008", DiagnosticDescriptors.Lexer.InvalidUnicodeEscape.Id },
        { "SILK1001", DiagnosticDescriptors.Parser.ExpectedToken.Id },
        { "SILK1015", DiagnosticDescriptors.Parser.ExpectedLoopAfterLabel.Id },
        { "SILK2001", DiagnosticDescriptors.Binder.UndefinedIdentifier.Id },
        { "SILK2007", DiagnosticDescriptors.Binder.ArgumentTypeMismatch.Id },
        { "SILK2009", DiagnosticDescriptors.Binder.TypeMismatch.Id },
        { "SILK2046", DiagnosticDescriptors.Binder.DuplicateWhenValue.Id },
        { "SILK9001", DiagnosticDescriptors.Internal.InternalCompilerError.Id },
    };

    [Theory]
    [MemberData(nameof(PinnedIds))]
    public void Registry_IdsArePinned(string expected, string actual)
    {
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Compiler_ConstructsDescriptorsOnlyInTheRegistry()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Silk.slnx")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        var compilerSources = Path.Combine(dir, "src", "Silk.Compiler");
        var registry = Path.Combine(compilerSources, "Diagnostics", "DiagnosticDescriptors.cs");
        var offenders = Directory.EnumerateFiles(compilerSources, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && f != registry)
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(
                File.ReadAllText(f),
                @"""SILK\d{4}""|new\s+DiagnosticDescriptor\s*\(|DiagnosticDescriptor\s+\w+\s*(=|=>)\s*new\s*\("))
            .Select(f => Path.GetRelativePath(dir, f))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Registry_EveryIdLiesInItsPhaseRange()
    {
        Assert.All(AllDescriptors(), d =>
        {
            Assert.Matches(@"^SILK\d{4}$", d.Descriptor.Id);
            var number = int.Parse(d.Descriptor.Id["SILK".Length..], CultureInfo.InvariantCulture);
            var (min, max) = PhaseRanges[d.Phase];
            Assert.True(number >= min && number <= max,
                $"{d.Phase}.{d.Name} has ID {d.Descriptor.Id}, outside SILK{min:D4}-SILK{max:D4}");
        });
    }
}
