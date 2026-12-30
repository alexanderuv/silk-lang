using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Silk.Compiler.Diagnostics;
using Silk.Compiler.Lexer;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using Silk.Compiler.Syntax;
using Silk.Compiler.Syntax.Nodes.Declarations;
using Silk.Compiler.Syntax.Nodes.Expressions;
using Silk.Compiler.Syntax.Nodes.Other;
using Silk.Compiler.Syntax.Nodes.Statements;
using Silk.Compiler.Syntax.Nodes.Types;
using Silk.Compiler.Text;
using static Silk.Compiler.Binding.MemberNames;
using static Silk.Compiler.Binding.VisibilityRules;
using static Silk.Compiler.Binding.WrittenNames;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The methods that are named like the accessors of a property, such as <c>get_X</c>. .NET matches an interface member with a
/// method by its name and signature alone, but an accessor cannot implement a method, nor a method an accessor.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Gets whether <paramref name="type"/> has the interface of <paramref name="member"/> only from its .NET base class, and the
    /// runtime takes a member of the other kind for it (see <see cref="FindTakenOfOtherKind"/>), which is reported.
    /// </summary>
    private bool IsTakenOfOtherKind(DeclaredTypeSymbol type, ValueSymbol member)
        => type.InterfacesOfDotNetBase.Except(type.AllInterfaces).Contains(member.ContainingType)
            && MethodsOf(member).OfType<MetadataMethod>().Any(slot => FindTakenOfOtherKind(type, slot) is not null);

    /// <summary>
    /// Finds the member that the runtime takes for <paramref name="slot"/>, a method or accessor of an interface that
    /// <paramref name="type"/> has only from its .NET base class: the first virtual one, from the outermost class of the program
    /// in, that a class declares whose direct base class is <c>abstract</c>.
    /// </summary>
    /// <returns>
    /// The member, or <see langword="null"/> if there is none, if it is of the same kind as <paramref name="slot"/>, or if the
    /// .NET base class implements that, or one of its interfaces does explicitly. A bridge then keeps the explicit
    /// implementation (see <see cref="BridgesToDefaultsOfDotNetBase"/>). One that the base class has only because of a member
    /// which it leaves out changes nothing, so that the class is an error as in one program.
    /// </returns>
    private FunctionSymbol? FindTakenOfOtherKind(DeclaredTypeSymbol type, MetadataMethod slot)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } dotNetBase }
            || dotNetBase.Implements(slot)
            || dotNetBase.HasBodyFor(slot) && dotNetBase.FindMatchFor(slot) is not null
            || FindNamedMember(slot.DeclaringType, slot) is { } member && FindClosestOverrides(type.InterfacesOfDotNetBase, member).Exists(IsExplicit))
        {
            return null;
        }

        ClassSymbol? taking = null;
        for (var current = type as ClassSymbol; current is not null; current = current.BaseClass)
        {
            if (current.HasAbstractBaseClass
                && FunctionsLike(current, slot).FirstOrDefault(static own => own.IsVirtual)?.EnclosingType == current)
            {
                taking = current;
            }
        }

        return taking is null ? null : FindRunningOfOtherKind(taking, slot);
    }

    /// <summary>
    /// Finds a method or accessor of <paramref name="member"/>, one of an interface that <paramref name="type"/> has, for which
    /// the type has only one of the other kind, with that one.
    /// </summary>
    /// <returns>
    /// The two, or <see langword="null"/> if there are none, if the type implements <paramref name="member"/> or keeps what its
    /// .NET base class has for it (see <see cref="IsKeptFromLibrary"/>), or if something has been reported about it.
    /// </returns>
    private (FunctionSymbol Slot, FunctionSymbol Found)? FindMatchOfOtherKind(DeclaredTypeSymbol type, ValueSymbol member)
    {
        // Those of an override in an interface are called through what it overrides.
        foreach (var slot in MethodsOf(member).Where(static slot => slot.CalledThrough.IsEmpty))
        {
            if (FindClosestOfOtherKind(type, slot) is { } found)
                return IsKeptFromLibrary(type, member) || IsImplementedByItsKind(type, member) || IsReported() ? null : (slot, found);
        }

        return null;

        bool IsReported()
            => member.DeclarationObstacle is not null || _unknownMembers.IsInConflict(type, member) || _unknownMembers.MayMeanFailed(type, member.Name);
    }

    /// <summary>
    /// Gets whether <paramref name="type"/> has an implementation of <paramref name="member"/>, one of an interface, or a member
    /// that would be one if it fitted, which is reported apart.
    /// </summary>
    private bool IsImplementedByItsKind(DeclaredTypeSymbol type, ValueSymbol member)
        => FindExplicitImplementation(type, member) is not null
            || (IsImplementedByDotNet(type, member) ? !RunsOtherKind(type, member) || FindImplementation(type, member) is not null
                // The member does not have to fit one that a .NET interface gives a body.
                : FindSettlingInterface(type, member) is null && FindMemberLike(type, member) is not null);

    /// <summary>
    /// Gets whether <paramref name="type"/> leaves <paramref name="member"/>, one of an interface, to its .NET base class, which
    /// implements it and whose implementation the runtime finds.
    /// </summary>
    private bool IsLeftToDotNet(DeclaredTypeSymbol type, ValueSymbol member) => IsImplementedByDotNet(type, member) && !RunsOtherKind(type, member);

    /// <summary>
    /// Gets whether the runtime would take a method for an accessor of <paramref name="member"/>, one of an interface that
    /// <paramref name="type"/> has, or an accessor for the method that it is.
    /// </summary>
    private bool RunsOtherKind(DeclaredTypeSymbol type, ValueSymbol member) => MethodsOf(member).Any(slot => FindRunningOfOtherKind(type, slot) is not null);

    /// <summary>
    /// Finds the method that the runtime would take for <paramref name="slot"/>, a method or accessor of an interface that
    /// <paramref name="type"/> has, if only one of the two is an accessor.
    /// </summary>
    private FunctionSymbol? FindRunningOfOtherKind(DeclaredTypeSymbol type, FunctionSymbol slot)
    {
        if (FunctionsLike(type, slot).FirstOrDefault(static own => own.IsVirtual) is not { } running || running.IsSpecialName == slot.IsSpecialName)
            return null;

        // A type of the program cannot have both, which has been reported.
        return running.EnclosingType is { } declaring && FunctionsNamed(declaring, slot.Name).Any(own => own.IsSpecialName == slot.IsSpecialName && MemberSignatures.HaveSameSlot(own, slot))
            ? null
            : running;
    }

    /// <summary>
    /// Finds the closest function that <paramref name="type"/> declares or inherits and that .NET could match with
    /// <paramref name="slot"/>, a method or accessor of an interface, although only one of the two is an accessor. As in C#, it
    /// does not have to be virtual.
    /// </summary>
    private FunctionSymbol? FindClosestOfOtherKind(DeclaredTypeSymbol type, FunctionSymbol slot)
        => FunctionsLike(type, slot).FirstOrDefault(own => own.IsSpecialName != slot.IsSpecialName);

    /// <summary>
    /// Gets the public methods and accessors of <paramref name="type"/> and its base classes, the closest first, that have the
    /// .NET name and signature of <paramref name="slot"/>, a method or accessor of an interface.
    /// </summary>
    private IEnumerable<FunctionSymbol> FunctionsLike(DeclaredTypeSymbol type, FunctionSymbol slot)
    {
        for (var current = type; current is not null; current = current.BaseClass)
        {
            foreach (var own in FunctionsNamed(current, slot.Name).Where(own => own.Visibility == Visibility.Public && MemberSignatures.HaveSameSlot(own, slot)))
                yield return own;
        }

        if (type is not ClassSymbol { DotNetBaseClass: { } dotNet })
            yield break;

        foreach (var own in dotNet.LookupLevels.Types.SelectMany(static level => level).SelectMany(static declaring => declaring.Methods))
        {
            if (own is { IsStatic: false, IsLeftOut: false } && MemberSignatures.HaveSameSlot(own, slot, dotNet.LookupLevels))
                yield return own;
        }
    }

    /// <summary>
    /// Gets the methods and accessors that <paramref name="type"/> declares under <paramref name="name"/>, their name in .NET. The
    /// type of a property is inferred if it is needed.
    /// </summary>
    private IEnumerable<FunctionSymbol> FunctionsNamed(DeclaredTypeSymbol type, string name)
    {
        foreach (var method in type.Methods.Where(method => method.Name == name))
            yield return method;

        if (name is not ['g' or 's', 'e', 't', '_', .. var ofProperty] || type.FindProperty(ofProperty) is not { } property)
            yield break;

        // The accessors need the type.
        _ = _inference.TypeOf(property);
        if (name[0] == 'g')
            yield return property.Getter;
        else if (property.Setter is { } setter)
            yield return setter;
    }
}
