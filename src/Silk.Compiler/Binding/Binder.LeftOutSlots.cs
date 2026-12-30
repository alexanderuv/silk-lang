using System.Collections.Immutable;
using Silk.Compiler.References;
using Silk.Compiler.Symbols;
using static Silk.Compiler.Symbols.MemberQuestions;

namespace Silk.Compiler.Binding;

/// <summary>
/// The members of base classes that an abstract member takes the place of, which an abstract class has for one that it leaves out.
/// A class like that has a bridge from the one to the other, because what overrides the first in the
/// program overrides both. In .NET they stay two, so that a subclass can run something else for each.
/// </summary>
internal sealed partial class Binder
{
    /// <summary>
    /// Makes <paramref name="type"/> run for the <see cref="LeftOutMember.Replaced"/> methods of <paramref name="leftOut"/> what the
    /// program does: its own overrides of them, or they themselves again if something runs for the interface member alone.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <param name="leftOut">What the class has for the abstract member.</param>
    /// <param name="bridges">The bridges of the class.</param>
    /// <returns>What the subclasses have.</returns>
    private LeftOutMember LeadReplaced(ClassSymbol type, LeftOutMember leftOut, List<(FunctionSymbol Member, FunctionSymbol Implementation)> bridges)
    {
        var remaining = ImmutableArray.CreateBuilder<ReplacedMethod>();
        foreach (var replaced in leftOut.Replaced)
        {
            var (method, @abstract, isLed) = replaced;
            var isLeftOut = leftOut.Methods.Contains(@abstract);
            if (_inherited.FunctionsNamed(type, method.Name).FirstOrDefault(own => own.Overridden == method) is { } own)
            {
                var isReached = isLed && !isLeftOut;
                if (own.OverriddenLeftOut is null)
                {
                    // .NET does not let a method with a more specific type override one that already has a bridge: with
                    // [PreserveBaseOverrides] it would also put it in the slot of that bridge, and then throw a
                    // TypeLoadException for a class further down.
                    if (OverridesInDotNet(type, own, @abstract))
                        own.OverriddenLeftOut = @abstract;
                    else if (own.HasMoreSpecificReturnType)
                        own.IsReachedByBridge = true;
                    else
                        isReached = true;
                }

                if (!isReached)
                    bridges.Add((method, own));
            }
            else if (isLed && isLeftOut && !method.IsAbstract && leftOut.Running is { } running && !IsPublicMemberOfClass(running))
            {
                bridges.Add((method, method));
                remaining.Add(replaced with { IsLed = false });
            }
            else
            {
                remaining.Add(replaced);
            }
        }

        return leftOut with { Replaced = remaining.DrainToImmutable() };
    }

    /// <summary>
    /// Makes what overrides <paramref name="added"/>, a new abstract member of a class, override those of the base classes too
    /// that it replaces: <paramref name="known"/>, the abstract one that a base class has for the same interface members, or else
    /// <paramref name="overridden"/>, one that a base class declares.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <param name="added">The member.</param>
    /// <param name="known">The one of a base class, or <see langword="null"/> if none has any.</param>
    /// <param name="overridden">The one that a base class declares, or <see langword="null"/>.</param>
    /// <param name="members">Those that the class has for other interface members.</param>
    /// <param name="bridges">The bridges of the class.</param>
    /// <returns>The <see cref="LeftOutMember.Replaced"/> methods of the new member.</returns>
    private static ImmutableArray<ReplacedMethod> Replace(
        ClassSymbol type,
        MemberSymbol added,
        LeftOutMember? known,
        MemberSymbol? overridden,
        List<LeftOutMember> members,
        List<(FunctionSymbol Member, FunctionSymbol Implementation)> bridges)
    {
        if (known is not null)
        {
            var pairs = MethodsToMatch(known.Member, added).Where(pair => known.Methods.Contains(pair.Member)).ToDictionary();
            foreach (var (method, implementation) in pairs)
            {
                if (known.HasBridge)
                    bridges.Add((method, implementation));
                else
                    implementation.OverriddenLeftOut = method;
            }

            return [.. known.Replaced.Where(replaced => pairs.ContainsKey(replaced.Abstract)).Select(replaced => replaced with { Abstract = pairs[replaced.Abstract] })];
        }

        if (overridden is null)
            return [];

        var replacing = MethodsToMatch(overridden, added).Where(static pair => pair.Member.IsVirtual).ToDictionary();
        // They lead no longer to what the class or a base class has settled for another abstract member.
        bridges.RemoveAll(bridge => replacing.ContainsKey(bridge.Member));
        foreach (var (method, implementation) in replacing)
        {
            bridges.Add((method, implementation));
            type.SlotBridges = [.. type.SlotBridges, .. FindOtherSlotsOf(type, method).Select(overridden => (overridden, method))];
        }

        for (var i = 0; i < members.Count; i++)
            members[i] = members[i] with { Replaced = members[i].Replaced.RemoveAll(replaced => replacing.ContainsKey(replaced.Method)) };
        return [.. replacing.Select(static pair => new ReplacedMethod(pair.Key, pair.Value, IsLed: true))];
    }

    /// <summary>
    /// Finds the methods of base classes of <paramref name="type"/> that <paramref name="method"/>, one of another, overrides with
    /// a more specific type, directly or not. Each has a slot of its own in .NET, which does not follow that of the method any
    /// more once the method has a bridge.
    /// </summary>
    private static List<FunctionSymbol> FindOtherSlotsOf(ClassSymbol type, FunctionSymbol method)
    {
        List<FunctionSymbol> found = [];
        for (var current = method; current is not null; current = NextOf(current))
        {
            if (current.ReturnType.DotNetType != (found.LastOrDefault() ?? method).ReturnType.DotNetType)
                found.Add(current);
        }

        return found;

        FunctionSymbol? NextOf(FunctionSymbol current)
            => current is MetadataMethod dotNet ? type.DotNetBaseClass!.WithOverridden(dotNet).Skip(1).FirstOrDefault() : current.OverriddenInDotNet;
    }

    /// <summary>
    /// Finds the <see cref="LeftOutMember.Replaced"/> methods of <paramref name="member"/>, one that a Silk compiler added to
    /// <paramref name="dotNet"/> or a class that this extends.
    /// </summary>
    private static ImmutableArray<ReplacedMethod> ReplacedInLibrary(MetadataTypeSymbol dotNet, MemberSymbol member)
        =>
        [
            .. MethodsOf(member).OfType<MetadataMethod>()
                .Select(@abstract => dotNet.FindReplacedBy(@abstract) is (var method, var isLed) ? new ReplacedMethod(method, @abstract, isLed) : (ReplacedMethod?)null)
                .OfType<ReplacedMethod>(),
        ];

    /// <summary>
    /// Finds the <see cref="LeftOutMember.Earlier"/> methods of <paramref name="member"/>, one that a Silk compiler added to
    /// <paramref name="dotNet"/> or a class that this extends.
    /// </summary>
    private static ImmutableArray<FunctionSymbol> EarlierInLibrary(MetadataTypeSymbol dotNet, MemberSymbol member)
        => [.. MethodsOf(member).OfType<MetadataMethod>().SelectMany(method => dotNet.WithOverridden(method).Skip(1))];

    /// <summary>A method or accessor that a base class declares, and that an abstract one takes the place of.</summary>
    /// <param name="Method">The method.</param>
    /// <param name="Abstract">The abstract one.</param>
    /// <param name="IsLed">Whether a call of the method runs what overrides the abstract one, because of a bridge.</param>
    private readonly record struct ReplacedMethod(FunctionSymbol Method, FunctionSymbol Abstract, bool IsLed);
}
