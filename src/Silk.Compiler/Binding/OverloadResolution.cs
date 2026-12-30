using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The answer to which overload a call refers to: one of the records below.
/// </summary>
internal abstract record OverloadResolution
{
    private OverloadResolution()
    {
    }

    /// <summary>Gets the candidates that accept the arguments and that the call can mean, as far as is known.</summary>
    public virtual ImmutableArray<Fit> Accepting => [];

    /// <summary>
    /// Gets which of <see cref="Candidates.OnOtherTypes"/> were chosen from, or <see langword="null"/> for the candidates themselves.
    /// </summary>
    public (BoundExpression Receiver, Candidates Candidates)? On { get; init; }

    /// <summary>The call refers to one function.</summary>
    /// <param name="Fit">The function, with the way the arguments fill its parameters.</param>
    /// <param name="AcceptsArguments">Whether it is known to accept the arguments. If not, it is the only one that can be meant.</param>
    public sealed record Chosen(Fit Fit, bool AcceptsArguments) : OverloadResolution
    {
        /// <inheritdoc/>
        public override ImmutableArray<Fit> Accepting => AcceptsArguments ? [Fit] : [];
    }

    /// <summary>Several candidates accept the arguments, and none is more specific than the others.</summary>
    /// <param name="Tied">The candidates.</param>
    /// <param name="Between">The declarations that the error names.</param>
    public sealed record Ambiguous(ImmutableArray<Fit> Tied, ImmutableArray<FunctionSymbol> Between) : OverloadResolution
    {
        /// <inheritdoc/>
        public override ImmutableArray<Fit> Accepting => Tied;
    }

    /// <summary>No candidate accepts the arguments, because of a member that is not a candidate.</summary>
    /// <param name="By">One that no program can use, or one of the other kind that hides those that would accept them.</param>
    /// <param name="AcceptsArguments">Whether <paramref name="By"/> accepts the arguments.</param>
    public sealed record Blocked(FunctionSymbol By, bool AcceptsArguments) : OverloadResolution;

    /// <summary>No candidate accepts the arguments, and several can be meant.</summary>
    /// <param name="IsReportedAtArguments">Whether only arguments that have an error of their own do not fit.</param>
    public sealed record NoneFits(bool IsReportedAtArguments) : OverloadResolution;

    /// <summary>The function depends on something that is not known because it has an error, which has been reported.</summary>
    /// <param name="Possible">The candidates that it can be, or none if it can also be a function that is not known.</param>
    public sealed record Unknown(ImmutableArray<Fit> Possible) : OverloadResolution
    {
        /// <inheritdoc/>
        public override ImmutableArray<Fit> Accepting => Possible;
    }

    /// <summary>The call creates an object of <paramref name="Type"/>, which is ambiguous or not known.</summary>
    public sealed record OfUnresolvedType(TypeLookup Type) : OverloadResolution;
}
