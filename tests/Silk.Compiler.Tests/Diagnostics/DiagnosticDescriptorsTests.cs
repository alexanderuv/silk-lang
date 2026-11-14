using System.Globalization;
using System.Reflection;
using Silk.Compiler.Diagnostics;

namespace Silk.Compiler.Tests.Diagnostics;

public class DiagnosticDescriptorsTests
{
    private static readonly Dictionary<string, (int Min, int Max)> PhaseRanges = new()
    {
        ["Lexer"] = (1, 999),
        ["Parser"] = (1001, 1999),
        ["Binder"] = (2001, 2999),
        ["Emitter"] = (3001, 3999),
        ["Internal"] = (9001, 9999),
    };

    private static IEnumerable<(string Phase, string Name, DiagnosticDescriptor Descriptor)> AllDescriptors() =>
        typeof(DiagnosticDescriptors)
            .GetNestedTypes(BindingFlags.Public)
            .SelectMany(phase => phase
                .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Where(f => f.FieldType == typeof(DiagnosticDescriptor))
                .Select(f => (phase.Name, f.Name, (DiagnosticDescriptor)f.GetValue(null)!)));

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
