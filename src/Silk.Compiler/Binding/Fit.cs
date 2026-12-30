using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// A candidate whose parameters a call's arguments fill, with the way they fill them.
/// </summary>
/// <param name="Candidate">The candidate.</param>
/// <param name="Function">The one of its declarations that is called.</param>
/// <param name="Mapping">The way the arguments fill its parameters.</param>
/// <param name="NamedBy">The declaration whose parameter names the arguments use.</param>
/// <param name="Defaults">
/// The declaration whose default values omitted arguments have, or <see langword="null"/> if they are those that
/// <paramref name="Function"/> has itself.
/// </param>
internal readonly record struct Fit(Candidate Candidate, FunctionSymbol Function, ArgumentMapping Mapping, FunctionSymbol NamedBy, FunctionSymbol? Defaults)
{
    /// <summary>Gets the declaration whose default values omitted arguments have.</summary>
    public FunctionSymbol DefaultsFrom => Defaults ?? Function;

    /// <summary>Gets whether every argument fills the same parameter as in <paramref name="other"/>.</summary>
    public bool HasSamePlacesAs(Fit other) => Mapping.ParameterForArgument.SequenceEqual(other.Mapping.ParameterForArgument);

    /// <summary>Gets the type of the parameter argument <paramref name="argument"/> fills.</summary>
    public TypeSymbol ParameterTypeFor(int argument) => ParameterFor(argument).Type;

    /// <summary>Gets the parameter argument <paramref name="argument"/> fills.</summary>
    public ParameterSymbol ParameterFor(int argument) => Function.Parameters[Mapping.ParameterForArgument[argument]];

    /// <summary>
    /// Gets whether some parameter receives no argument, and so takes its default. A
    /// <c>vararg</c> parameter without arguments is empty instead.
    /// </summary>
    public bool FillsFromADefault
    {
        get
        {
            var parameters = Function.Parameters;
            return Mapping.ArgumentForParameter.Index().Any(filled => filled.Item < 0 && !parameters[filled.Index].IsVararg);
        }
    }
}
