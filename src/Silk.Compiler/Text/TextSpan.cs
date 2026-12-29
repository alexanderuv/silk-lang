namespace Silk.Compiler.Text;

/// <summary>
/// Represents a span of text in a source document: the <paramref name="Length"/>
/// characters that begin at offset <paramref name="Start"/>.
/// </summary>
/// <param name="Start">The start position of this span.</param>
/// <param name="Length">The length of this span.</param>
public readonly record struct TextSpan(int Start, int Length)
{
    /// <summary>
    /// Gets the exclusive end position of this span.
    /// </summary>
    public int End => Start + Length;

    /// <summary>
    /// Creates a span from start and end positions.
    /// </summary>
    public static TextSpan FromBounds(int start, int end) => new(start, end - start);

    /// <summary>
    /// Gets whether <paramref name="other"/> is in this span. An empty one may be at its end.
    /// </summary>
    internal bool Contains(TextSpan other) => other.Start >= Start && other.End <= End;

    /// <summary>
    /// Formats the span as the half-open range <c>[start..end)</c>.
    /// </summary>
    public override string ToString() => $"[{Start}..{End})";
}
