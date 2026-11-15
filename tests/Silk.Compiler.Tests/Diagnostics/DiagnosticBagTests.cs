using Silk.Compiler.Diagnostics;
using Silk.Compiler.Text;

namespace Silk.Compiler.Tests.Diagnostics;

public sealed class DiagnosticBagTests
{
    private static readonly DiagnosticDescriptor First = DiagnosticDescriptors.Parser.UnexpectedToken;
    private static readonly DiagnosticDescriptor Second = DiagnosticDescriptors.Binder.TypeMismatch;

    [Fact]
    public void MergeInSourceOrder_InterleavesByPosition()
    {
        var first = Bag((First, 5), (First, 20));
        var second = Bag((Second, 1), (Second, 10), (Second, 30));

        var merged = DiagnosticBag.MergeInSourceOrder(first, second);

        Assert.Equal([1, 5, 10, 20, 30], merged.Select(d => d.Span.Start));
    }

    [Fact]
    public void MergeInSourceOrder_KeepsEachBagsOwnOrder()
    {
        // A phase may report a later position first; the merge does not reorder it.
        var first = Bag((First, 15), (First, 14));
        var second = Bag((Second, 0));

        var merged = DiagnosticBag.MergeInSourceOrder(first, second);

        Assert.Equal([0, 15, 14], merged.Select(d => d.Span.Start));
    }

    [Fact]
    public void MergeInSourceOrder_AtTheSamePosition_PutsTheFirstBagFirst()
    {
        var merged = DiagnosticBag.MergeInSourceOrder(Bag((First, 3)), Bag((Second, 3)));

        Assert.Equal([First, Second], merged.Select(d => d.Descriptor));
    }

    private static DiagnosticBag Bag(params (DiagnosticDescriptor Descriptor, int Start)[] diagnostics)
    {
        var bag = new DiagnosticBag();
        foreach (var (descriptor, start) in diagnostics)
            bag.Report(descriptor, new TextSpan(start, 1), "x", "y");
        return bag;
    }
}
