using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Diagnostics;

public class DiagnosticTests
{
    [Fact]
    public void DiagnosticDescriptor_HasCorrectProperties()
    {
        var descriptor = new DiagnosticDescriptor("TEST001", "Test Title", "Test message: {0}", DiagnosticSeverity.Error);

        Assert.Equal("TEST001", descriptor.Id);
        Assert.Equal("Test Title", descriptor.Title);
        Assert.Equal("Test message: {0}", descriptor.MessageFormat);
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
        var descriptor = new DiagnosticDescriptor("TEST001", "Test", "Message", DiagnosticSeverity.Error);

        bag.Report(descriptor, new TextSpan(0, 1));

        Assert.Equal(1, bag.Count);
        Assert.True(bag.HasErrors);
    }

    [Fact]
    public void DiagnosticBag_WarningDoesNotCountAsError()
    {
        var bag = new DiagnosticBag();
        var descriptor = new DiagnosticDescriptor("TEST001", "Test", "Message", DiagnosticSeverity.Warning);

        bag.Report(descriptor, new TextSpan(0, 1));

        Assert.Equal(1, bag.Count);
        Assert.False(bag.HasErrors);
    }

    [Fact]
    public void Diagnostic_FormatsMessage()
    {
        var descriptor = new DiagnosticDescriptor("TEST001", "Test", "Value is {0}", DiagnosticSeverity.Error);
        var bag = new DiagnosticBag();

        bag.Report(descriptor, new TextSpan(0, 1), 42);

        var diagnostic = bag.First();
        Assert.Equal("Value is 42", diagnostic.Message);
    }

    [Fact]
    public void Diagnostic_HasCorrectSpan()
    {
        var descriptor = new DiagnosticDescriptor("TEST001", "Test", "Message", DiagnosticSeverity.Error);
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
        var descriptor = new DiagnosticDescriptor("TEST001", "Test", "Message", DiagnosticSeverity.Error);

        bag1.Report(descriptor, new TextSpan(0, 1));
        bag2.Report(descriptor, new TextSpan(5, 1));

        bag1.AddRange(bag2);

        Assert.Equal(2, bag1.Count);
    }

    [Fact]
    public void DiagnosticBag_IsEnumerable()
    {
        var bag = new DiagnosticBag();
        var descriptor = new DiagnosticDescriptor("TEST001", "Test", "Message", DiagnosticSeverity.Error);

        bag.Report(descriptor, new TextSpan(0, 1));
        bag.Report(descriptor, new TextSpan(5, 1));

        var list = bag.ToList();
        Assert.Equal(2, list.Count);
    }

    [Fact]
    public void Diagnostic_ToStringIncludesIdAndMessage()
    {
        var descriptor = new DiagnosticDescriptor("TEST001", "Test", "Test message", DiagnosticSeverity.Error);
        var bag = new DiagnosticBag();

        bag.Report(descriptor, new TextSpan(0, 1));

        var diagnostic = bag.First();
        var str = diagnostic.ToString();

        Assert.Contains("TEST001", str);
        Assert.Contains("Test message", str);
    }
}
