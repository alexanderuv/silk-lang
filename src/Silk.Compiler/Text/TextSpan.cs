namespace Silk.Compiler.Text;

/// <summary>
/// Represents a span of text in a source document.
/// </summary>
public readonly struct TextSpan : IEquatable<TextSpan>
{
    private readonly int _start;
    private readonly int _length;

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

    public bool Equals(TextSpan other) => _start == other._start && _length == other._length;

    public override bool Equals(object? obj) => obj is TextSpan other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(_start, _length);

    public static bool operator ==(TextSpan left, TextSpan right) => left.Equals(right);

    public static bool operator !=(TextSpan left, TextSpan right) => !left.Equals(right);

    public override string ToString() => $"[{_start}..{End})";
}
