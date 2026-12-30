using System.Diagnostics;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.VisibilityRules;

namespace Silk.Compiler.Binding;

/// <summary>The errors about members and types that a program cannot use, either anywhere or where it tries to.</summary>
internal static class UnusableMembers
{
    /// <summary>
    /// Gets the error that no program can use <paramref name="member"/> of <paramref name="type"/>.
    /// </summary>
    public static Diagnostic ObstacleError(TextSpan name, NamedTypeSymbol type, string member, MemberObstacle obstacle) => obstacle.Kind switch
    {
        MemberObstacleKind.NeedsFeature => new(DiagnosticDescriptors.Binder.MemberNeedsUnsupportedFeature, name, notes: [], type.SilkType.Name, member, obstacle.Text),
        MemberObstacleKind.CannotBeUsed => new(DiagnosticDescriptors.Binder.UnusableMember, name, notes: [], type.SilkType.Name, member, obstacle.Text),
        MemberObstacleKind.CannotBeCreated => new(DiagnosticDescriptors.Binder.CannotCreateType, name, notes: [], type.SilkType.Name, obstacle.Text),
        MemberObstacleKind.NeedsReference or MemberObstacleKind.NeedsOtherVersion => MissingTypeError(name, obstacle),
        _ => throw new UnreachableException($"Unexpected obstacle '{obstacle.Kind}'."),
    };

    /// <summary>
    /// Gets the error that what is at <paramref name="span"/> needs a type that the references do not have.
    /// </summary>
    public static Diagnostic MissingTypeError(TextSpan span, MemberObstacle missing)
        => new(
            missing.Kind == MemberObstacleKind.NeedsReference
                ? DiagnosticDescriptors.Binder.TypeNotReferenced
                : DiagnosticDescriptors.Binder.TypeNotInReferencedVersion,
            span,
            notes: [],
            missing.Text,
            missing.Assembly ?? "");

    /// <summary>Says why no type can have a .NET type as a supertype whose abstract member <paramref name="member"/> it cannot see.</summary>
    public static string DescribeInaccessible(string member) => $"its abstract member '{member}' is not accessible";

    /// <summary>Describes a type that no value can have, as the subject of an error.</summary>
    public static string DescribeType(MemberObstacle obstacle)
        => obstacle == MemberObstacle.GenericTypes ? "A generic type"
            : obstacle == MemberObstacle.Delegates ? "A delegate type"
            : obstacle == MemberObstacle.RefStructs ? "A 'ref struct' type"
            : "A type that uses a feature this compiler does not know";

    /// <summary>Gets the error that the code at <paramref name="site"/> cannot use <paramref name="member"/>.</summary>
    public static Diagnostic InaccessibleError(TextSpan span, string name, HiddenMember member, UseSite site)
    {
        if (FindClassOfReceiver(member, site) is not { } needed)
            return new(DiagnosticDescriptors.Binder.InaccessibleMember, span, notes: [], name, member.Visibility);

        var (declaring, @class) = TypeNames.Of(member.Declaring, needed);
        return new(DiagnosticDescriptors.Binder.ProtectedMemberOfOtherReceiver, span, notes: [], declaring, name, @class);
    }

    /// <summary>
    /// Gets the error that <paramref name="name"/> can mean a member or type of two interfaces. <paramref name="findName"/> finds the name
    /// that leads to each of them there.
    /// </summary>
    public static Diagnostic AmbiguousStaticError(string name, TextSpan span, NamedTypeSymbol first, NamedTypeSymbol second, Func<NamedTypeSymbol, string?> findName)
    {
        var (firstName, secondName) = (findName(first), findName(second));
        return new(
            DiagnosticDescriptors.Binder.AmbiguousStaticMember,
            span,
            notes: [],
            name,
            TokenSpelling.InCode(firstName ?? first.FullName),
            TokenSpelling.InCode(secondName ?? second.FullName),
            firstName is null || secondName is null ? "" : "; use it through one of these interfaces");
    }

    public static Diagnostic InternalTypeError(TextSpan span, string name)
        => new(DiagnosticDescriptors.Binder.InaccessibleMember, span, notes: [], name, "internal");
}
