using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Compares the signatures of two methods, constructors, accessors or indexers, whether the program or another assembly
/// declares them. Each comparison answers one question, and nothing is reported here.
/// </summary>
/// <remarks>
/// A signature with a type that has an error is like no other, so nothing follows from it. The type arguments of the .NET base classes
/// come from the <see cref="LookupLevels"/> of the type that has both members. Without them, a type parameter is the same
/// only as itself.
/// </remarks>
internal static class MemberSignatures
{
    /// <summary>
    /// Gets whether two members of the same name are one for Silk, so that one can override or implement the other, or stand for the same
    /// member of another interface: they are the <see cref="AreSameButForReferenceKinds">same but for the kinds of reference</see>,
    /// and these <see cref="HaveSameReferenceKinds">are the same</see> too.
    /// </summary>
    /// <param name="first">A member.</param>
    /// <param name="second">Another one.</param>
    /// <param name="levels">The type arguments of the base classes, if the members are seen from a type that has some.</param>
    public static bool AreSame(FunctionSymbol first, FunctionSymbol second, LookupLevels? levels = null)
        => AreSameButForReferenceKinds(first, second, levels) && HaveSameReferenceKinds(first, second);

    /// <summary>
    /// Gets whether <paramref name="first"/> and <paramref name="second"/>, which have the same name or are both indexers, are
    /// two properties, or two methods or indexers with the same parameters. A member is always the same as itself, also a method
    /// that <see cref="AreSame"/> says is like no other: one with a parameter of unknown type, or a generic one of .NET.
    /// </summary>
    public static bool AreSameMember(MemberSymbol first, MemberSymbol second)
        => first == second
            || (first is FunctionSymbol method ? second is FunctionSymbol other && AreSame(method, other) : second is not FunctionSymbol);

    /// <summary>
    /// Gets whether <paramref name="member"/> and <paramref name="other"/> have the same name, and are two properties or two
    /// methods with the same parameters.
    /// </summary>
    public static bool AreLike(MemberSymbol member, MemberSymbol other) => member.Name == other.Name && AreSameMember(member, other);

    /// <summary>
    /// Gets whether a member looks like the other one of the same name, although it can be another one: they have the
    /// <see cref="HaveSameParameters">same parameters</see> for .NET, which does not tell <c>ref</c> from <c>out</c>, and
    /// <see cref="TakeSameNulls">take null for the same ones</see>.
    /// </summary>
    /// <remarks>A generic method is like no other, because Silk cannot declare one yet that could take its place.</remarks>
    /// <inheritdoc cref="AreSame" path="/param"/>
    public static bool AreSameButForReferenceKinds(FunctionSymbol first, FunctionSymbol second, LookupLevels? levels = null)
        => first.Arity == 0 && HaveSameParameters(first, second, levels) && TakeSameNulls(first, second);

    /// <summary>
    /// Gets whether two members have the <see cref="HaveSameParameters">same parameters</see> for .NET, but do not
    /// <see cref="TakeSameNulls">take null for the same ones</see>, so that only Silk could tell them apart.
    /// </summary>
    /// <inheritdoc cref="AreSame" path="/param"/>
    public static bool DifferOnlyInNull(FunctionSymbol first, FunctionSymbol second, LookupLevels? levels = null)
        => HaveSameParameters(first, second, levels) && !TakeSameNulls(first, second);

    /// <summary>
    /// Gets whether two members have the same parameters for .NET: as many, of the same types and as many type parameters. A
    /// <c>vararg</c> parameter takes an array. An <c>in</c> parameter differs from a <c>ref</c> one, but <c>ref</c> does not
    /// from <c>out</c>, and the <c>?</c> of a reference type does not count.
    /// </summary>
    /// <inheritdoc cref="AreSame" path="/param"/>
    public static bool HaveSameParameters(FunctionSymbol first, FunctionSymbol second, LookupLevels? levels = null)
    {
        if (first.Parameters.Count != second.Parameters.Count || first.Arity != second.Arity)
            return false;
        if (ProviderFor(first, second) is not { } provider)
            return first.Parameters.Zip(second.Parameters).All(static pair => AreSameInDotNet(pair.First, pair.Second));

        return Identify(first).Zip(Identify(second)).All(static pair => pair.First is not null && pair.First == pair.Second);

        IEnumerable<string?> Identify(FunctionSymbol member)
            => member is MetadataFunction dotNet
                ? dotNet.IdentifyParameters(TypeArgumentsOf(dotNet, levels))
                : member.Parameters.Select(parameter => provider.Identify(TypeInDotNet(parameter)) is { } type
                    ? $"{(parameter.IsIn ? "in " : "")}{type}{(parameter.ReferenceKind == ReferenceKind.None ? "" : "&")}"
                    : null);
    }

    /// <summary>
    /// Gets whether the runtime takes one method or accessor for the other if both are virtual, so that it overrides or implements
    /// it: the names and the whole signatures are the same, with the return type and its modifiers, which mark an <c>init</c> setter or a
    /// <c>ref readonly</c> return. The runtime does not tell <c>ref</c> from <c>out</c>.
    /// </summary>
    /// <inheritdoc cref="AreSame" path="/param"/>
    public static bool HaveSameSlot(FunctionSymbol first, FunctionSymbol second, LookupLevels? levels = null)
    {
        return first.Name == second.Name
            && first.IsStatic == second.IsStatic
            && HaveSameParameters(first, second, levels)
            && (ProviderFor(first, second) is { } provider
                ? Identify(first, provider) is { } type && type == Identify(second, provider)
                : AreSameInDotNet(first.ReturnType, second.ReturnType));

        string? Identify(FunctionSymbol method, TypeIdentityProvider provider)
            => method is MetadataMethod dotNet ? dotNet.IdentifyReturnType(TypeArgumentsOf(dotNet, levels)) : provider.Identify(method.ReturnType);
    }

    /// <summary>
    /// Gets whether the author of one member can have meant the other: the parameters are the same but for a <c>?</c>, also that of a value
    /// type, though .NET can tell those apart.
    /// </summary>
    public static bool AreAlikeButForNull(FunctionSymbol first, FunctionSymbol second)
        => first.Parameters.Count == second.Parameters.Count
            && first.Arity == second.Arity
            && HaveSameReferenceKinds(first, second)
            && first.Parameters.Zip(second.Parameters).All(static pair =>
                pair.First.IsVararg == pair.Second.IsVararg && AreSameInDotNet(pair.First.Type.NonNullable, pair.Second.Type.NonNullable));

    /// <summary>
    /// Gets whether two members with as many parameters take a variable for the same ones and in the same way: <c>ref</c>, <c>out</c> or
    /// <c>in</c>. C# tells <c>ref</c> from <c>out</c>, unlike the runtime.
    /// </summary>
    public static bool HaveSameReferenceKinds(FunctionSymbol first, FunctionSymbol second)
        => first.Parameters.Zip(second.Parameters).All(static pair => pair.First.ReferenceKind == pair.Second.ReferenceKind);

    /// <summary>
    /// Gets whether each parameter of two members with as many takes null in both or in neither. Between two members of another
    /// language that does not count.
    /// </summary>
    public static bool TakeSameNulls(FunctionSymbol first, FunctionSymbol second)
        => MemberQuestions.IsOfOtherLanguage(first) && MemberQuestions.IsOfOtherLanguage(second) || !TakesMoreNulls(first, second) && !TakesMoreNulls(second, first);

    /// <summary>
    /// Gets whether <paramref name="member"/> takes null for a parameter for which <paramref name="other"/>, one with as many, does not.
    /// </summary>
    public static bool TakesMoreNulls(FunctionSymbol member, FunctionSymbol other)
        => member.Parameters.Zip(other.Parameters).Any(static pair => TakesMoreNulls(pair.First, pair.Second));

    /// <summary>
    /// Gets whether <paramref name="parameter"/> takes null and <paramref name="other"/> does not.
    /// </summary>
    public static bool TakesMoreNulls(ParameterSymbol parameter, ParameterSymbol other)
        => parameter.Type is NullableTypeSymbol && other.Type is not NullableTypeSymbol;

    private static bool AreSameInDotNet(ParameterSymbol first, ParameterSymbol second)
        => first.TakesVariable == second.TakesVariable && first.IsIn == second.IsIn && AreSameInDotNet(TypeInDotNet(first), TypeInDotNet(second));

    /// <summary>
    /// Gets the type of a parameter as .NET has it, for which a <c>vararg</c> parameter is one that takes an array.
    /// </summary>
    private static TypeSymbol TypeInDotNet(ParameterSymbol parameter)
        => parameter.IsVararg && parameter.Type.NonNullable != TypeSymbol.Error ? new ArrayTypeSymbol(parameter.Type.DotNetType) : parameter.Type;

    private static bool AreSameInDotNet(TypeSymbol first, TypeSymbol second)
        => first.NonNullable != TypeSymbol.Error && first.WithoutNulls == second.WithoutNulls;

    private static ImmutableArray<string> TypeArgumentsOf(MetadataFunction member, LookupLevels? levels)
        => levels?.TypeArgumentsOf(member.DeclaringType) ?? [];

    /// <summary>
    /// Gets what writes the types of the two members as texts that can be compared, or <see langword="null"/> if both are of the
    /// program, whose own types only it knows.
    /// </summary>
    private static TypeIdentityProvider? ProviderFor(FunctionSymbol first, FunctionSymbol second)
        => (first as MetadataFunction ?? second as MetadataFunction)?.DeclaringType.IdentityProvider;

    /// <summary>
    /// Gets whether <paramref name="own"/> takes no null where <paramref name="implemented"/>, a method or accessor of an interface
    /// with as many parameters, does.
    /// </summary>
    public static bool RefusesNull(FunctionSymbol own, MetadataMethod implemented)
    {
        // No property of Silk can say that only its setter takes null, as [AllowNull] does.
        var isSetter = implemented.IsSpecialName && implemented.Parameters.Count > 0;
        return (!isSetter || implemented.Property is { Type: NullableTypeSymbol }) && TakesMoreNulls(implemented, own);
    }
}
