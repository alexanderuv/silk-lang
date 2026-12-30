using Silk.Compiler.References;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.Binding;

/// <summary>Which types a parameter, or a member that is assigned, takes.</summary>
internal static class ParameterTypes
{
    /// <summary>
    /// Gets the type that an argument for <paramref name="parameter"/> of <paramref name="function"/>
    /// converts to: that of the parameter, but a .NET one of an array that may hold nulls also takes
    /// one that does not. <c>Print</c> takes every value, also null.
    /// </summary>
    public static TypeSymbol ArgumentType(FunctionSymbol function, ParameterSymbol parameter)
        => function.Intrinsic == Intrinsic.Print ? new NullableTypeSymbol(parameter.Type) : TypeTakenBy(function, parameter.Type);

    /// <summary>
    /// Gets the type that a value converts to when <paramref name="member"/> takes it as one of type
    /// <paramref name="type"/>, in an argument or an assignment. In Silk, that is <paramref name="type"/> itself.
    /// </summary>
    public static TypeSymbol TypeTakenBy(MemberSymbol member, TypeSymbol type) => type switch
    {
        _ when !member.IsOfOtherLanguage => type,
        ArrayTypeSymbol array => array.ForArgument,
        NullableTypeSymbol { UnderlyingType: ArrayTypeSymbol array } => new NullableTypeSymbol(array.ForArgument),
        _ => type,
    };

    /// <summary>
    /// Finds the type of <paramref name="variable"/> that keeps it from being passed for <paramref name="parameter"/>, a
    /// <c>ref</c> or <c>out</c> one, or returns <see langword="null"/> if it can be. It is the only type that the variable has,
    /// unless it is a .NET field of which only what is read or only what is assigned may be null. One of the two then has to be
    /// that of the parameter, and no null may get where the other has none.
    /// </summary>
    public static TypeSymbol? FindMismatch(BoundExpression variable, ParameterSymbol parameter)
    {
        if (variable is not BoundFieldExpression { Field: MetadataField { AssignedType: var assigned } }
            || assigned == variable.Type
            || parameter.Type != assigned && parameter.Type != variable.Type)
        {
            return IsExactType(variable.Type, parameter.Type) ? null : variable.Type;
        }

        return parameter.Type is NullableTypeSymbol && assigned is not NullableTypeSymbol ? assigned
            : parameter.IsRef && variable.Type is NullableTypeSymbol && parameter.Type is not NullableTypeSymbol ? variable.Type
            : null;
    }

    /// <summary>
    /// Gets whether a variable of type <paramref name="variable"/> can be passed for a <c>ref</c> or
    /// <c>out</c> parameter of type <paramref name="parameter"/>: no conversion applies.
    /// A type that failed to bind matches every type.
    /// </summary>
    public static bool IsExactType(TypeSymbol variable, TypeSymbol parameter)
        => variable == parameter || variable == TypeSymbol.Error || parameter == TypeSymbol.Error;
}
