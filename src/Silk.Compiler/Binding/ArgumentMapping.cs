using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>
/// The way a call's arguments are matched to a function's parameters: positional
/// arguments fill parameters from the left, a named argument fills the parameter with
/// its name, a named argument may be followed by a positional one only when it is in
/// its own position, each parameter receives at most one argument, and a parameter
/// with a default may receive none. A <c>vararg</c> parameter instead receives any number
/// of arguments: every positional argument from its position on, so the parameters after
/// it are filled by name.
/// </summary>
/// <remarks>
/// The mapping depends only on the parameters and the argument names, not on types, so
/// it reports problems as <see cref="Errors"/> instead of diagnostics. A caller that
/// binds one function turns them into diagnostics; one that weighs several candidates
/// can use them to discard the candidates that do not fit.
/// </remarks>
internal sealed class ArgumentMapping
{
    private ArgumentMapping(
        ImmutableArray<int> parameterForArgument,
        ImmutableArray<int> argumentForParameter,
        ImmutableArray<ArgumentMappingError> errors)
    {
        ParameterForArgument = parameterForArgument;
        ArgumentForParameter = argumentForParameter;
        Errors = errors;
    }

    /// <summary>
    /// Gets, for each argument, the index of the parameter it fills, or <c>-1</c> when
    /// it fills none.
    /// </summary>
    public ImmutableArray<int> ParameterForArgument { get; }

    /// <summary>
    /// Gets, for each parameter, the index of the argument that fills it, the first one
    /// for a <c>vararg</c> parameter, or <c>-1</c> when no argument does.
    /// </summary>
    public ImmutableArray<int> ArgumentForParameter { get; }

    /// <summary>
    /// Gets the problems found, in argument order, followed by one
    /// <see cref="ArgumentMappingErrorKind.MissingArgument"/> per unfilled parameter
    /// that is not <c>vararg</c> and has no default.
    /// </summary>
    public ImmutableArray<ArgumentMappingError> Errors { get; }

    /// <summary>
    /// Gets whether every argument fills a parameter and every parameter that needs an
    /// argument has one.
    /// </summary>
    public bool Succeeded => Errors.IsEmpty;

    /// <summary>
    /// Matches arguments to <paramref name="parameters"/>.
    /// </summary>
    /// <param name="parameters">The parameters of the function being called.</param>
    /// <param name="argumentNames">
    /// For each argument in source order, its name, or <see langword="null"/> for a
    /// positional argument.
    /// </param>
    public static ArgumentMapping Map(IReadOnlyList<ParameterSymbol> parameters, ReadOnlySpan<string?> argumentNames)
    {
        var parameterForArgument = new int[argumentNames.Length];
        var argumentForParameter = new int[parameters.Count];
        Array.Fill(argumentForParameter, -1);
        var errors = ImmutableArray.CreateBuilder<ArgumentMappingError>();
        var vararg = IndexOfVararg(parameters);

        // Set once a named argument fills a parameter other than the one at its position;
        // from then on a positional argument has no position to fill.
        var afterMisplacedNamed = false;
        var reportedTooMany = false;

        for (var i = 0; i < argumentNames.Length; i++)
        {
            parameterForArgument[i] = -1;
            var name = argumentNames[i];

            if (name is null)
            {
                if (afterMisplacedNamed)
                {
                    errors.Add(new(ArgumentMappingErrorKind.PositionalAfterMisplacedNamed, i, -1));
                }
                else if (vararg >= 0 && i >= vararg)
                {
                    FillVararg(i);
                }
                else if (i >= parameters.Count)
                {
                    // One report covers every extra argument.
                    if (!reportedTooMany)
                        errors.Add(new(ArgumentMappingErrorKind.TooMany, i, -1));
                    reportedTooMany = true;
                }
                else
                {
                    Fill(i, i);
                }

                continue;
            }

            var parameter = IndexOf(parameters, name);
            if (parameter < 0)
            {
                errors.Add(new(ArgumentMappingErrorKind.UnknownName, i, -1));
                continue;
            }

            afterMisplacedNamed |= parameter != i;
            Fill(i, parameter);
        }

        for (var p = 0; p < argumentForParameter.Length; p++)
        {
            if (argumentForParameter[p] < 0 && parameters[p] is { HasDefault: false, IsVararg: false })
                errors.Add(new(ArgumentMappingErrorKind.MissingArgument, -1, p));
        }

        return new ArgumentMapping(
            ImmutableCollectionsMarshal.AsImmutableArray(parameterForArgument),
            ImmutableCollectionsMarshal.AsImmutableArray(argumentForParameter),
            errors.ToImmutable());

        void Fill(int argument, int parameter)
        {
            if (argumentForParameter[parameter] >= 0)
            {
                errors.Add(new(ArgumentMappingErrorKind.ParameterAlreadyGiven, argument, parameter));
                return;
            }

            argumentForParameter[parameter] = argument;
            parameterForArgument[argument] = parameter;
        }

        void FillVararg(int argument)
        {
            if (argumentForParameter[vararg] < 0)
                argumentForParameter[vararg] = argument;

            parameterForArgument[argument] = vararg;
        }
    }

    /// <summary>
    /// Gets the index of the first <c>vararg</c> parameter, or <c>-1</c> when there is none.
    /// </summary>
    private static int IndexOfVararg(IReadOnlyList<ParameterSymbol> parameters)
    {
        for (var p = 0; p < parameters.Count; p++)
        {
            if (parameters[p].IsVararg)
                return p;
        }

        return -1;
    }

    private static int IndexOf(IReadOnlyList<ParameterSymbol> parameters, string name)
    {
        for (var p = 0; p < parameters.Count; p++)
        {
            if (string.Equals(parameters[p].Name, name, StringComparison.Ordinal))
                return p;
        }

        return -1;
    }
}

/// <summary>
/// The kinds of problem <see cref="ArgumentMapping"/> finds.
/// </summary>
internal enum ArgumentMappingErrorKind
{
    /// <summary>A named argument names no parameter.</summary>
    UnknownName,

    /// <summary>An argument fills a parameter an earlier argument already filled.</summary>
    ParameterAlreadyGiven,

    /// <summary>A positional argument follows a named argument that is not in its own position.</summary>
    PositionalAfterMisplacedNamed,

    /// <summary>A positional argument comes after the last parameter, and none is <c>vararg</c>.</summary>
    TooMany,

    /// <summary>No argument fills a parameter that is not <c>vararg</c> and has no default.</summary>
    MissingArgument,
}

/// <summary>
/// A problem found while matching arguments to parameters.
/// </summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="ArgumentIndex">The argument at fault, or <c>-1</c> for a missing argument.</param>
/// <param name="ParameterIndex">The parameter concerned, or <c>-1</c> when there is none.</param>
internal readonly record struct ArgumentMappingError(ArgumentMappingErrorKind Kind, int ArgumentIndex, int ParameterIndex);
