using System.Globalization;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Diagnostics;

public sealed class DiagnosticTests
{
    [Fact]
    public void DiagnosticDescriptor_HasCorrectProperties()
    {
        var descriptor = DiagnosticDescriptors.Lexer.InvalidCharacter;

        Assert.Equal("SILK0001", descriptor.Id);
        Assert.Equal("Invalid character", descriptor.Title);
        Assert.Equal("Invalid character '{0}'", descriptor.MessageFormat);
        Assert.Equal(DiagnosticSeverity.Error, descriptor.Severity);
    }

    [Fact]
    public void DiagnosticBag_StartsEmpty()
    {
        var bag = new DiagnosticBag();

        Assert.Equal(0, bag.Count);
        Assert.False(bag.HasErrors);
    }

    [Fact]
    public void DiagnosticBag_ReportAddsError()
    {
        var bag = new DiagnosticBag();
        var descriptor = DiagnosticDescriptors.Lexer.UnterminatedString;

        bag.Report(descriptor, new TextSpan(0, 1));

        Assert.Equal(1, bag.Count);
        Assert.True(bag.HasErrors);
    }

    [Fact]
    public void DiagnosticBag_WarningDoesNotCountAsError()
    {
        var bag = new DiagnosticBag();
        var descriptor = DiagnosticDescriptors.Binder.DuplicateWhenValue;

        bag.Report(descriptor, new TextSpan(0, 1), "1");

        Assert.Equal(1, bag.Count);
        Assert.False(bag.HasErrors);
    }

    [Fact]
    public void Diagnostic_FormatsMessage()
    {
        var descriptor = DiagnosticDescriptors.Lexer.InvalidCharacter;
        var bag = new DiagnosticBag();

        bag.Report(descriptor, new TextSpan(0, 1), '#');

        var diagnostic = bag.First();
        Assert.Equal("Invalid character '#'", diagnostic.Message);
    }

    [Fact]
    public void Diagnostic_FormatsMessageWithInvariantCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "~";
        var bag = new DiagnosticBag();
        bag.Report(DiagnosticDescriptors.Lexer.InvalidCharacter, new TextSpan(0, 1), -1);
        var previous = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = culture;

            Assert.Equal("Invalid character '-1'", bag.First().Message);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Diagnostic_HasCorrectSpan()
    {
        var descriptor = DiagnosticDescriptors.Lexer.UnterminatedString;
        var bag = new DiagnosticBag();
        var span = new TextSpan(10, 5);

        bag.Report(descriptor, span);

        var diagnostic = bag.First();
        Assert.Equal(10, diagnostic.Span.Start);
        Assert.Equal(5, diagnostic.Span.Length);
    }

    [Fact]
    public void DiagnosticBag_AddRangeCombinesBags()
    {
        var bag1 = new DiagnosticBag();
        var bag2 = new DiagnosticBag();
        var descriptor = DiagnosticDescriptors.Lexer.UnterminatedString;

        bag1.Report(descriptor, new TextSpan(0, 1));
        bag2.Report(descriptor, new TextSpan(5, 1));

        bag1.AddRange(bag2);

        Assert.Equal(2, bag1.Count);
    }

    [Fact]
    public void DiagnosticBag_IsEnumerable()
    {
        var bag = new DiagnosticBag();
        var descriptor = DiagnosticDescriptors.Lexer.UnterminatedString;

        bag.Report(descriptor, new TextSpan(0, 1));
        bag.Report(descriptor, new TextSpan(5, 1));

        var list = bag.ToList();
        Assert.Equal(2, list.Count);
    }

    [Fact]
    public void Diagnostic_ToStringIncludesIdAndMessage()
    {
        var descriptor = DiagnosticDescriptors.Lexer.UnterminatedString;
        var bag = new DiagnosticBag();

        bag.Report(descriptor, new TextSpan(0, 1));

        var diagnostic = bag.First();
        var str = diagnostic.ToString();

        Assert.Contains("SILK0002", str, StringComparison.Ordinal);
        Assert.Contains("Unterminated string literal", str, StringComparison.Ordinal);
    }
}
