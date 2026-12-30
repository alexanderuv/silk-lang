using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// Compares what two members with the same name and parameters say: their types, what they say about null, and their accessors. Which
/// type inherits the members makes no difference here.
/// </summary>
/// <param name="types">The types of the program, and the names of types.</param>
/// <param name="memberTypes">The types of the members.</param>
/// <param name="core">The .NET types of the program's references.</param>
internal sealed class MemberComparison(ProgramTypes types, IMemberTypes memberTypes, CoreTypes core)
{
    /// <summary>
    /// Finds what keeps <paramref name="member"/> from fitting <paramref name="other"/>, one that it overrides or may implement.
    /// </summary>
    public Misfits MisfitsOf(MemberSymbol member, MemberSymbol other) => MisfitsOf(member, memberTypes.TypeOf(member), other);

    /// <summary>
    /// Finds what keeps <paramref name="member"/> from fitting <paramref name="other"/> with <paramref name="type"/>, which may only just
    /// have been inferred for it.
    /// </summary>
    public Misfits MisfitsOf(MemberSymbol member, TypeSymbol type, MemberSymbol other)
        => MemberFit.Find(member, type, other, memberTypes.TypeOf(other), IsSubtypeForOverride);

    /// <summary>
    /// Gets whether nothing but <paramref name="ignored"/> keeps <paramref name="member"/> from fitting
    /// <paramref name="implemented"/>. An error in the type of either has been reported, or will be once every body is bound.
    /// </summary>
    public bool Fits(MemberSymbol member, MemberSymbol implemented, Misfits ignored)
        => (MisfitsOf(member, implemented) & ~(ignored | Misfits.Unknown)) == Misfits.None;

    /// <summary>
    /// Gets whether <paramref name="member"/> has a more specific type than <paramref name="other"/>, as far as both are known.
    /// </summary>
    public bool HasMoreSpecificType(MemberSymbol member, MemberSymbol other)
        => member.IsTypeKnown && other.IsTypeKnown && memberTypes.TypeOf(member) != memberTypes.TypeOf(other)
            && (core.IsSubtypeWithNull(memberTypes.TypeOf(member), memberTypes.TypeOf(other)) || DifferByBoxing(member, other));

    /// <summary>
    /// Gets whether only <paramref name="member"/> can have the more specific type of it and <paramref name="other"/>, because
    /// of a header that has been reported (see <see cref="ProgramTypes.MayDeriveFrom"/>). Its uses then report nothing about the supertypes that are not known.
    /// </summary>
    private bool MayHaveMoreSpecificType(MemberSymbol member, MemberSymbol other)
        => member.IsTypeKnown
            && other.IsTypeKnown
            && types.MayDeriveFrom(memberTypes.TypeOf(member), memberTypes.TypeOf(other))
            && !types.MayDeriveFrom(memberTypes.TypeOf(other), memberTypes.TypeOf(member));

    /// <summary>
    /// Gets whether <paramref name="member"/> says more about the member that implements it than <paramref name="other"/>, a
    /// property of the same name, or a method or indexer that also has the same parameters: it has the accessors of the other
    /// and one more, or the same ones and a type that is more specific, or may be (see <see cref="MayHaveMoreSpecificType"/>).
    /// </summary>
    public bool HasMoreAccessorsOrMoreSpecificType(MemberSymbol member, MemberSymbol other)
        => HasAccessorsOf(member, other)
            && (!HasAccessorsOf(other, member) || HasMoreSpecificType(member, other) || MayHaveMoreSpecificType(member, other));

    /// <summary>
    /// Gets whether a class can implement both <paramref name="member"/> and <paramref name="other"/> with a member that has the
    /// type and the accessors of the first.
    /// </summary>
    public bool SaysAtLeast(MemberSymbol member, MemberSymbol other)
        => HasAccessorsOf(member, other) && (memberTypes.TypeOf(member) == memberTypes.TypeOf(other) || !member.HasSetter && !other.HasSetter && IsSubtypeForOverride(memberTypes.TypeOf(member), memberTypes.TypeOf(other)));

    /// <summary>
    /// Gets whether <paramref name="member"/> and <paramref name="other"/> have the same type and accessors.
    /// </summary>
    public bool SaysTheSame(MemberSymbol member, MemberSymbol other)
        => memberTypes.TypeOf(member) == memberTypes.TypeOf(other) && HasAccessorsOf(member, other) && HasAccessorsOf(other, member);

    /// <summary>
    /// Gets whether there is a type that a member can have which implements or overrides both <paramref name="first"/> and
    /// <paramref name="second"/>: that of one of them, or of an object that has both types.
    /// </summary>
    public bool CanHaveOneImplementation(MemberSymbol first, MemberSymbol second)
    {
        var (type, other) = (memberTypes.TypeOf(first), memberTypes.TypeOf(second));
        if (type == other || type == TypeSymbol.Error || other == TypeSymbol.Error)
            return true;

        // No member returns both 'Nothing' and another type.
        if (type == TypeSymbol.Nothing || other == TypeSymbol.Nothing)
            return false;

        var haveSetter = first.HasSetter || second.HasSetter;
        // A 'T' fits a 'T?' too. For a property of another language, what its setter takes is compared apart.
        if (!haveSetter || first.IsOfOtherLanguage || second.IsOfOtherLanguage)
            (type, other) = (type.DotNetType, other.DotNetType);

        return type == other
            || !haveSetter
            && (types.MayBeOneObject(type, other)
                || type is { HasValue: true, IsValueType: false }
                    && other is { HasValue: true, IsValueType: false }
                    && OperatorTable.CanBeOneObject(type, other, core));
    }

    /// <summary>
    /// Gets whether the type of neither of <paramref name="first"/> and <paramref name="second"/>, two interface members with
    /// the same name and parameters, fits both.
    /// </summary>
    public bool HaveAmbiguousTypes(MemberSymbol first, MemberSymbol second)
    {
        var (one, other) = (memberTypes.TypeOf(first), memberTypes.TypeOf(second));
        if (one == TypeSymbol.Error || other == TypeSymbol.Error || DifferByBoxing(first, second) || DifferByBoxing(second, first))
            return false;

        return !CanHaveOneImplementation(first, second)
            || one != other
                && (first.HasSetter || second.HasSetter
                    || !core.IsSubtypeWithNull(one, other) && !core.IsSubtypeWithNull(other, one) && !types.MayDeriveFrom(one, other) && !types.MayDeriveFrom(other, one));
    }

    /// <summary>
    /// Gets whether <paramref name="specific"/> and <paramref name="general"/> are members of interfaces, and a value of the
    /// type of the first converts to that of the second only by boxing. One member could then implement both,
    /// which is not yet supported.
    /// </summary>
    public bool DifferByBoxing(MemberSymbol specific, MemberSymbol general)
        => specific.ContainingType is { IsInterface: true }
            && general.ContainingType is { IsInterface: true }
            && !general.HasSetter
            && memberTypes.TypeOf(specific) is { IsValueType: true } type
            && memberTypes.TypeOf(general) is { IsValueType: false } reference
            && Conversions.IsImplicit(type, reference, types);

    /// <summary>
    /// Gets whether <paramref name="found"/>, a property with a setter, does not implement <paramref name="member"/>, one of a C#
    /// interface, because only one of their types is nullable, so that no property has the type of both. If both have a
    /// setter, that is only so for two of .NET: a property of the program is told which member it does not implement.
    /// </summary>
    public bool DifferByNullWithSetter(MemberSymbol found, MemberSymbol member)
        => !member.HasSetter ? MisfitsOf(found, member).HasFlag(Misfits.SetterNull)
            : found.IsFromLibrary
                && found.HasSetter
                && member.IsOfOtherLanguage
                && memberTypes.TypeOf(found) != memberTypes.TypeOf(member)
                && (MisfitsOf(found, member) & (Misfits.Null | Misfits.SetterNull)) != Misfits.None;

    /// <summary>
    /// Gets whether a use of <paramref name="declarations"/> can mean <paramref name="declaration"/>, one of them, because it
    /// fits all the others (see <see cref="FindMostSpecific"/>). Several with the same type do.
    /// </summary>
    public bool FitsAll(FunctionSymbol declaration, IReadOnlyCollection<FunctionSymbol> declarations)
        => declarations.All(other => other == declaration
            || MemberSignatures.FindParameterThatRefusesNull(declaration, other) is null && !HaveAmbiguousTypes(declaration, other) && HasAccessorsOf(declaration, other) && !HasMoreAccessorsOrMoreSpecificType(other, declaration));

    /// <summary>
    /// Finds the one of <paramref name="declarations"/> of a method or indexer in several interfaces that a use of it means: the
    /// first whose type fits all the others. An indexer must also have the accessors of the others.
    /// </summary>
    /// <returns>The declaration, or <see langword="null"/> if none fits all the others, so that they are not one member.</returns>
    public FunctionSymbol? FindMostSpecific(IReadOnlyCollection<FunctionSymbol> declarations)
        => declarations.FirstOrDefault(declaration => FitsAll(declaration, declarations));

    /// <summary>
    /// Gets whether a member of type <paramref name="actual"/> can override one of the supertype <paramref name="expected"/>:
    /// a value of it is already one of the other, without boxing or a <c>Nullable</c>. A struct that
    /// <see cref="ProgramTypes.ListsClass"/> may be meant to be a class.
    /// </summary>
    public bool IsSubtypeForOverride(TypeSymbol actual, TypeSymbol expected)
        => actual.HasValue && (!actual.IsValueType || types.ListsClass(actual.NonNullable)) && (core.IsSubtypeWithNull(actual, expected) || types.MayDeriveFrom(actual, expected));
}
