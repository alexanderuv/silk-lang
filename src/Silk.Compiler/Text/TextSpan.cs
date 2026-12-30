namespace Silk.Compiler.Text;

/// <summary>A part of a source text.</summary>
/// <param name="Start">The offset of the first character.</param>
/// <param name="Length">The number of characters.</param>
public readonly record struct TextSpan(int Start, int Length)
{
    /// <summary>Gets the offset after the last character.</summary>
    public int End => Start + Length;

    /// <summary>Creates a span that ends before <paramref name="end"/>.</summary>
    public static TextSpan FromBounds(int start, int end) => new(start, end - start);

    /// <summary>Gets whether another span is in this one. An empty one may be at its end.</summary>
    internal bool Contains(TextSpan other) => other.Start >= Start && other.End <= End;

    /// <summary>Returns the span as <c>[start..end)</c>.</summary>
    public override string ToString() => $"[{Start}..{End})";
}
