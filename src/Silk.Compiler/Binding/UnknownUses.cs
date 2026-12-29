using Silk.Compiler.Syntax;

namespace Silk.Compiler.Binding;

/// <summary>
/// Collects where code uses a declaration whose type is not known because of an error elsewhere.
/// </summary>
internal sealed class UnknownUses
{
    private readonly HashSet<int> _starts = [];

    /// <summary>
    /// Gets where these uses start in the source.
    /// </summary>
    public IReadOnlySet<int> Starts => _starts;

    /// <summary>
    /// Gets how much code without a known type has been bound, whatever the reason is.
    /// </summary>
    public int Unknown { get; private set; }

    /// <summary>
    /// Adds <paramref name="code"/>, whose type is not known, unless a part of it is the reason: one that was bound after the first
    /// <paramref name="unknown"/> of <see cref="Unknown"/>.
    /// </summary>
    public void Add(SyntaxNode code, int unknown)
    {
        if (Unknown == unknown)
            _starts.Add(code.Span.Start);
        Unknown++;
    }

    /// <summary>
    /// Counts code whose type is not known because of an error in the code around it.
    /// </summary>
    public void Skip() => Unknown++;
}
