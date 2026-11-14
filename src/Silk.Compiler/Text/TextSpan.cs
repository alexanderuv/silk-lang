namespace Silk.Compiler.Text;

/// <summary>
/// Represents a span of text in a source document.
/// </summary>
public readonly struct TextSpan : IEquatable<TextSpan>
{
    private readonly int _start;
    private readonly int _length;

    /// <summary>
    /// Creates a span that begins at offset <paramref name="start"/> and covers
    /// <paramref name="length"/> characters.
    /// </summary>
    public TextSpan(int start, int length)
    {
        _start = start;
        _length = length;
    }

    /// <summary>
    /// Gets the start position of this span.
    /// </summary>
    public int Start => _start;

    /// <summary>
    /// Gets the length of this span.
    /// </summary>
    public int Length => _length;

    /// <summary>
    /// Gets the exclusive end position of this span.
    /// </summary>
    public int End => _start + _length;

    /// <summary>
    /// Creates a span from start and end positions.
    /// </summary>
    public static TextSpan FromBounds(int start, int end) => new(start, end - start);

    /// <summary>
    /// Returns whether <paramref name="other"/> has the same start and length as this span.
    /// </summary>
    public bool Equals(TextSpan other) => _start == other._start && _length == other._length;

    /// <summary>
    /// Returns whether <paramref name="obj"/> is a <see cref="TextSpan"/> with the same start and length.
    /// </summary>
    public override bool Equals(object? obj) => obj is TextSpan other && Equals(other);

    /// <summary>
    /// Returns a hash code combining the start and length, consistent with <see cref="Equals(TextSpan)"/>.
    /// </summary>
    public override int GetHashCode() => HashCode.Combine(_start, _length);

    /// <summary>
    /// Returns whether two spans have the same start and length.
    /// </summary>
    public static bool operator ==(TextSpan left, TextSpan right) => left.Equals(right);

    /// <summary>
    /// Returns whether two spans differ in start or length.
    /// </summary>
    public static bool operator !=(TextSpan left, TextSpan right) => !left.Equals(right);

    /// <summary>
    /// Formats the span as the half-open range <c>[start..end)</c>.
    /// </summary>
    public override string ToString() => $"[{_start}..{End})";
}
