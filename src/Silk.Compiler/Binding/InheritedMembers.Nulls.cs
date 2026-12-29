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
/// How members that implement or override one of an interface differ from it in what may be null.
/// </summary>
internal sealed partial class InheritedMembers
{
    /// <summary>
    /// Finds the method that .NET runs for a call with the signature of <paramref name="inherited"/> on an object of
    /// <paramref name="type"/>, which has that from its .NET base class. What this one says about null decides whether
    /// <paramref name="inherited"/> can implement a member of an interface: the closest method of Silk with the .NET parameters, or
    /// the closest one that overrides <paramref name="inherited"/> or hides it with the same signature.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <param name="inherited">The method or accessor.</param>
    /// <param name="member">The method or accessor of an interface, which has the .NET parameters of <paramref name="inherited"/>.</param>
    public FunctionSymbol FindRunningFor(DeclaredTypeSymbol type, MetadataMethod inherited, FunctionSymbol member)
    {
        if (type is not ClassSymbol { DotNetBaseClass: { } baseClass })
            return inherited;

        for (var current = type; current is not null; current = current.BaseClass)
        {
            if (FunctionsNamed(current, member.Name).FirstOrDefault(IsLike) is { } own)
                return own;
        }

        return baseClass.LookupLevels.Types.SelectMany(static level => level)
            .SelectMany(static declaring => declaring.Methods)
            .FirstOrDefault(own => own == inherited
                || own is { IsStatic: false, IsLeftOut: false } && own.Name == member.Name && IsLike(own)
                    && (own.DeclaringType.Assembly.IsSilk || memberTypes.TypeOf(own).DotNetType == memberTypes.TypeOf(inherited).DotNetType || baseClass.RunTheSame(inherited, own)))
            ?? inherited;

        bool IsLike(FunctionSymbol own)
            => own.Visibility == Visibility.Public && own.IsSpecialName == member.IsSpecialName && MemberSignatures.HaveSameParameters(own, member, baseClass.LookupLevels);
    }

    /// <summary>
    /// Finds the method that <see cref="FindRunningFor"/> does for <paramref name="inherited"/>, if it takes null in other parameters
    /// than <paramref name="member"/>, a method or accessor of an interface, so that neither implements that. Where both
    /// are from another language, <paramref name="inherited"/> implements it all the same. But if a member of Silk
    /// overrides one of the two, null must not reach a method that takes none.
    /// </summary>
    /// <returns>The method, or <see langword="null"/> if it fits.</returns>
    public FunctionSymbol? FindUnlikeFor(DeclaredTypeSymbol type, MetadataMethod inherited, FunctionSymbol member)
    {
        var running = FindRunningFor(type, inherited, member);
        var fits = !IsOfOtherLanguage(member) || member is not MetadataMethod slot ? MemberSignatures.TakeSameNulls(running, member)
            : !MemberSignatures.RefusesNull(running, slot) || IsOfOtherLanguage(running) && !IsOverriddenInSilk(type, slot);
        return fits ? null : running;
    }

    /// <summary>
    /// Gets whether <paramref name="dotNet"/>, a class that <paramref name="type"/> extends, runs a public method for
    /// <paramref name="slot"/> that takes no null where that does, and an interface of Silk that the type has overrides that. The member
    /// of Silk is then left to its default or to the type.
    /// </summary>
    public static bool IsReplacedInSilk(DeclaredTypeSymbol type, MetadataTypeSymbol dotNet, MetadataMethod slot)
        => IsOverriddenInSilk(type, slot) && dotNet.FindPublicRunFor(slot) is { } run && MemberSignatures.RefusesNull(run, slot);

    /// <summary>
    /// Finds the methods of interfaces that <paramref name="type"/> inherits with a default and that .NET would match with a method
    /// of a class, the closest one, only because it does not see that a reference type is nullable in one of the two. A base class
    /// that has the interface has been looked at itself. A struct inherits no such method, and an own one is an error.
    /// </summary>
    /// <returns>Each with the method of the class, and what a bridge calls, or <see langword="null"/> if none can.</returns>
    public IEnumerable<(FunctionSymbol Slot, FunctionSymbol Method, FunctionSymbol? Body)> DefaultsLikeMethods(DeclaredTypeSymbol type)
    {
        if (type is not ClassSymbol @class)
            yield break;

        HashSet<NamedTypeSymbol> matched = [.. type.ReimplementedInterfaces];
        foreach (var (slot, @default) in DefaultsWhere(@class, slot => matched.Contains(slot.ContainingType!)))
        {
            if (FindMethodLike(slot) is { } method)
                yield return (slot, method, @default.Body);
        }

        FunctionSymbol? FindMethodLike(FunctionSymbol slot)
        {
            // What the class of C# runs for its own interface can also be hidden, or not virtual.
            if (slot is MetadataMethod { IsSpecialName: false } ofDotNet && @class.DotNetBaseClass is { } dotNet && IsReplacedInSilk(type, dotNet, ofDotNet))
                return dotNet.FindPublicRunFor(ofDotNet);

            return !slot.IsSpecialName && FunctionsLike(type, slot).FirstOrDefault(static own => own.IsVirtual) is { } own && !own.IsSpecialName
                && (MemberSignatures.DifferOnlyInNull(own, slot, LookupLevels.Of(type)) || own is MetadataMethod inherited && FindUnlikeFor(type, inherited, slot) is not null) ? own : null;
        }
    }
}
