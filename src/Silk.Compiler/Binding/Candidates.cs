using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The functions, methods or constructors a call may refer to, or the indexers a subscript may.
/// </summary>
/// <param name="Levels">Those that can be used, by lookup level, innermost first, without empty levels.</param>
/// <param name="Unusable">The .NET methods or indexers of the name that no program can use, which are not candidates.</param>
internal readonly record struct Candidates(ImmutableArray<ImmutableArray<Candidate>> Levels, ImmutableArray<FunctionSymbol> Unusable)
{
    /// <summary>Gets those of every level.</summary>
    public IEnumerable<Candidate> All => Levels.SelectMany(static level => level);

    /// <summary>Gets the functions of every level.</summary>
    public IEnumerable<FunctionSymbol> Functions => All.Select(static candidate => candidate.Function);

    /// <summary>Gets these with the result of <paramref name="change"/> for each candidate.</summary>
    public Candidates Select(Func<Candidate, Candidate> change) => this with { Levels = [.. Levels.Select(level => level.Select(change).ToImmutableArray())] };

    /// <summary>
    /// Gets the type of the name when it is ambiguous, or when its import or declaration failed. The
    /// call is then one of a function only if a function accepts it, and constructors are
    /// candidates only to tell that. It is <see langword="null"/> for any other name.
    /// </summary>
    public TypeLookup? UnresolvedType { get; init; }

    /// <summary>Gets whether the name may mean a member whose declaration failed or is not decided yet, so that none is to be chosen.</summary>
    public bool MayMeanFailed { get; init; }

    /// <summary>Gets whether nothing of the name is known, not even something that no program can use.</summary>
    public bool IsEmpty => Levels.IsEmpty && Unusable.IsEmpty;

    /// <summary>Gets whether it is certain that the call can mean nothing that a program can use.</summary>
    public bool IsKnownToHaveNone => Levels.IsEmpty && !MayMeanFailed && !MayMissInherited && !MayMissConstructors && UnresolvedType is null;

    /// <summary>
    /// Gets whether the name may also be that of a method that a class inherits and that is not known,
    /// because it or the type that has it has been reported. That no candidate fits is then not
    /// reported. The same goes for a struct, which inherits the default members of its interfaces.
    /// </summary>
    public bool MayMissInherited { get; init; }

    /// <summary>
    /// Gets whether the name may mean something else than the type whose constructors these are, which is not known. That no
    /// candidate fits is then not reported either.
    /// </summary>
    public bool MayMissConstructors { get; init; }

    /// <summary>
    /// Gets the type that a call is made on, or that the code around a call by name alone is in. It is <see langword="null"/> for any other
    /// call or subscript.
    /// </summary>
    public NamedType? CalledOn { get; init; }

    /// <summary>
    /// Gets the candidate that <paramref name="hider"/>, which hides another one, is or is declared with. If there is none, because it is
    /// static or no program can use it, it counts only for itself.
    /// </summary>
    public Candidate CandidateFor(FunctionSymbol hider)
        => All.FirstOrDefault(candidate => candidate.Function == hider)
            ?? All.FirstOrDefault(candidate => candidate.Declarations.Contains(hider))
            ?? new(hider);

    /// <summary>
    /// Gets the candidates that a smart-cast value has through each other type, which count where those before them do not
    /// accept the arguments, with the value as one of that type.
    /// </summary>
    public IReadOnlyList<(BoundExpression Receiver, Candidates Candidates)> OnOtherTypes { get; init; } = [];
}
