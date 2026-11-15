using System.Text;

namespace Silk.Testing;

/// <summary>
/// Captures what a program run in this process writes to <see cref="Console.Out"/>, separately
/// for each run, so programs can run in parallel tests.
/// </summary>
/// <remarks>
/// The first capture replaces <see cref="Console.Out"/> with a writer that forwards each write to
/// the capture of the current asynchronous flow, or to the original writer outside any capture.
/// </remarks>
internal static class ConsoleCapture
{
    private static readonly AsyncLocal<TextWriter?> Target = new();
    private static readonly Lazy<TextWriter> Original = new(Install);

    /// <summary>
    /// Sends what the current flow writes to <see cref="Console.Out"/> to <paramref name="writer"/>
    /// until the returned scope is disposed.
    /// </summary>
    public static Scope RedirectTo(TextWriter writer)
    {
        _ = Original.Value;
        var previous = Target.Value;
        Target.Value = writer;
        return new Scope(previous);
    }

    private static TextWriter Install()
    {
        var original = Console.Out;
        Console.SetOut(new RoutingWriter(original));
        return original;
    }

    /// <summary>
    /// Restores, when disposed, the writer that was current before <see cref="RedirectTo"/>.
    /// </summary>
    public readonly struct Scope(TextWriter? previous) : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose() => Target.Value = previous;
    }

    private sealed class RoutingWriter(TextWriter original) : TextWriter
    {
        private TextWriter Current => Target.Value ?? original;

        public override Encoding Encoding => original.Encoding;

        public override void Write(char value) => Current.Write(value);

        public override void Write(char[] buffer, int index, int count) => Current.Write(buffer, index, count);

        public override void Write(string? value) => Current.Write(value);

        public override void WriteLine(string? value) => Current.WriteLine(value);

        public override void Flush() => Current.Flush();
    }
}
