using System.Collections.Immutable;
using Silk.Compiler.Symbols;

namespace Silk.Compiler.References;

/// <summary>
/// Compares the signatures of two functions of the program or of .NET. One with an error type is like no other. Without
/// the <see cref="LookupLevels"/> of the type that has both, a type parameter is the same only as itself.
/// </summary>
internal static class MemberSignatures
{
    /// <summary>
    /// Gets whether two members of the same name are one for Silk, so that one can override or implement the other.
    /// </summary>
    public static bool AreSame(FunctionSymbol first, FunctionSymbol second, LookupLevels? levels = null)
        => AreSameButForReferenceKinds(first, second, levels) && HaveSameReferenceKinds(first, second);

    /// <summary>
    /// Gets whether two members with the same name are two properties, or two functions that <see cref="AreSame"/>. A
    /// member is always the same as itself, also a function that <see cref="AreSame"/> says is like no other.
    /// </summary>
    public static bool AreSameMember(MemberSymbol first, MemberSymbol second)
        => first == second
            || (first is FunctionSymbol method ? second is FunctionSymbol other && AreSame(method, other) : second is not FunctionSymbol);

    /// <summary>Gets whether two members have the same name and <see cref="AreSameMember"/>.</summary>
    public static bool AreLike(MemberSymbol member, MemberSymbol other) => member.Name == other.Name && AreSameMember(member, other);

    /// <summary>
    /// Gets whether two members of the same name are the same, or only <c>ref</c> and <c>out</c> tell them apart. A
    /// generic method is like no other, because Silk cannot declare one that could take its place.
    /// </summary>
    public static bool AreSameButForReferenceKinds(FunctionSymbol first, FunctionSymbol second, LookupLevels? levels = null)
        => first.Arity == 0 && HaveSameParameters(first, second, levels);

    /// <summary>
    /// Gets whether two members have the same parameters for .NET, and as many type parameters. An <c>in</c> parameter
    /// differs from a <c>ref</c> one, but <c>ref</c> does not from <c>out</c>, and the <c>?</c> of a reference type
    /// does not count.
    /// </summary>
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
    /// Gets whether the runtime takes one method or accessor for the other if both are virtual. The return type counts
    /// too, with its modifiers, which mark an <c>init</c> setter or a <c>ref readonly</c> return.
    /// </summary>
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
    /// Gets whether the author of one member can have meant the other: the parameters are the same but for a <c>?</c>,
    /// also that of a value type, although .NET can tell those apart.
    /// </summary>
    public static bool AreAlikeButForNull(FunctionSymbol first, FunctionSymbol second)
        => first.Parameters.Count == second.Parameters.Count
            && first.Arity == second.Arity
            && HaveSameReferenceKinds(first, second)
            && first.Parameters.Zip(second.Parameters).All(static pair =>
                pair.First.IsVararg == pair.Second.IsVararg && AreSameInDotNet(pair.First.Type.NonNullable, pair.Second.Type.NonNullable));

    /// <summary>
    /// Gets whether two members with as many parameters have <c>ref</c>, <c>out</c> and <c>in</c> at the same ones.
    /// This tells <c>ref</c> from <c>out</c>, as C# does and the runtime does not.
    /// </summary>
    public static bool HaveSameReferenceKinds(FunctionSymbol first, FunctionSymbol second)
        => first.Parameters.Zip(second.Parameters).All(static pair => pair.First.ReferenceKind == pair.Second.ReferenceKind);

    private static bool AreSameInDotNet(ParameterSymbol first, ParameterSymbol second)
        => first.TakesVariable == second.TakesVariable && first.IsIn == second.IsIn && AreSameInDotNet(TypeInDotNet(first), TypeInDotNet(second));

    // In .NET, a 'vararg' parameter is one that takes an array.
    private static TypeSymbol TypeInDotNet(ParameterSymbol parameter)
        => parameter.IsVararg && parameter.Type.NonNullable != TypeSymbol.Error ? new ArrayTypeSymbol(parameter.Type.DotNetType) : parameter.Type;

    private static bool AreSameInDotNet(TypeSymbol first, TypeSymbol second)
        => first.NonNullable != TypeSymbol.Error && first.WithoutNulls == second.WithoutNulls;

    private static ImmutableArray<string> TypeArgumentsOf(MetadataFunction member, LookupLevels? levels)
        => levels?.TypeArgumentsOf(member.DeclaringType) ?? [];

    /// <summary>
    /// Gets what writes the types of the two members as texts that can be compared, or <see langword="null"/> if the
    /// program declares both, whose types are compared directly.
    /// </summary>
    private static TypeIdentityProvider? ProviderFor(FunctionSymbol first, FunctionSymbol second)
        => (first as MetadataFunction ?? second as MetadataFunction)?.DeclaringType.IdentityProvider;

    /// <summary>
    /// Finds the first parameter of <paramref name="own"/> that takes no null where that of
    /// <paramref name="overridden"/> does. Between two members of another language, that does not count.
    /// </summary>
    public static ParameterSymbol? FindParameterThatRefusesNull(FunctionSymbol own, FunctionSymbol overridden)
    {
        // No property of Silk can say that only its setter takes null, as [AllowNull] does.
        var isOnlyInSetter = overridden is MetadataMethod { IsSpecialName: true, Property.Type: not NullableTypeSymbol };
        return isOnlyInSetter || own.IsOfOtherLanguage && overridden.IsOfOtherLanguage
            ? null
            : own.Parameters.Zip(overridden.Parameters).FirstOrDefault(static pair => RefusesNull(pair.First, pair.Second)).First;
    }

    public static bool RefusesNull(ParameterSymbol own, ParameterSymbol overridden)
        => own.Type is not NullableTypeSymbol && overridden.Type is NullableTypeSymbol;
}
