using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// What a call of the program can refer to, with the default values of its parameters: a
/// <see cref="BoundFunction"/> or a <see cref="BoundConstructor"/>.
/// </summary>
internal abstract class BoundCallable
{
    /// <summary>
    /// Creates it from its parameters and their default values.
    /// </summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="defaults">For each parameter, its default value, or <see langword="null"/>.</param>
    /// <param name="defaultConstants">
    /// For each parameter, the constant of its default as the binder bound it, or
    /// <see langword="null"/>. The lowerer passes on the bound one's, so lowering
    /// a default never makes it a constant.
    /// </param>
    /// <exception cref="ArgumentException">
    /// <paramref name="defaults"/> or <paramref name="defaultConstants"/> does not have
    /// one entry per parameter, or a parameter has a default constant but no default.
    /// </exception>
    protected BoundCallable(
        IReadOnlyList<ParameterSymbol> parameters, IReadOnlyList<BoundExpression?> defaults, IReadOnlyList<ConstantValue?> defaultConstants)
    {
        if (defaults.Count != parameters.Count)
            throw new ArgumentException("There is one default entry per parameter.", nameof(defaults));
        if (defaultConstants.Count != parameters.Count)
            throw new ArgumentException("There is one default constant entry per parameter.", nameof(defaultConstants));
        for (var i = 0; i < parameters.Count; i++)
        {
            if (defaultConstants[i] is not null && defaults[i] is null)
                throw new ArgumentException($"Parameter {i} has a default constant but no default.", nameof(defaultConstants));
        }

        Parameters = parameters;
        Defaults = defaults;
        DefaultConstants = defaultConstants;
    }

    /// <summary>
    /// Gets the parameters.
    /// </summary>
    public IReadOnlyList<ParameterSymbol> Parameters { get; }

    /// <summary>
    /// Gets, for each parameter, its default value converted to the parameter type, or
    /// <see langword="null"/> when it has none.
    /// </summary>
    public IReadOnlyList<BoundExpression?> Defaults { get; }

    /// <summary>
    /// Gets, for each parameter, the compile-time constant of its default as the source
    /// wrote it (a literal or <c>null</c>, possibly converted to the parameter type), or
    /// <see langword="null"/> when it has no default or the default is not a constant.
    /// Only these defaults are visible to C#.
    /// </summary>
    public IReadOnlyList<ConstantValue?> DefaultConstants { get; }
}
